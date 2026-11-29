using System.Threading.Channels;

using MediatR;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

using NSubstitute;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Tests.Integration.Time;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class TradingScheduleSyncBackgroundServiceTests
{
    [SetUp]
    public void SetUp()
    {
        _sent = Channel.CreateUnbounded<SyncTInvestTradingScheduleCommand>();
        _time = new WatchedTimeProvider(Start);
        _logger = new FakeLogger<TradingScheduleSyncBackgroundService>();
        _sender = Substitute.For<ISender>();
        Answer(Read);
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    private const string Venue = "moex_mrng_evng_e_wknd_dlr";

    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private static readonly SyncTInvestTradingScheduleResult Read = new SyncTInvestTradingScheduleResult(Venue, SharesOnVenue: 240, SharesElsewhere: 0, Days: 8);

    private Channel<SyncTInvestTradingScheduleCommand> _sent = null!;
    private IConfigurationRoot _configuration = null!;
    private WatchedTimeProvider _time = null!;
    private FakeLogger<TradingScheduleSyncBackgroundService> _logger = null!;
    private ISender _sender = null!;
    private ServiceProvider? _services;
    private TradingScheduleSyncBackgroundService? _service;

    // Every read the service sends is answered by the next answer, the last one again once they run out.
    private void Answer(params Func<SyncTInvestTradingScheduleCommand, Task<SyncTInvestTradingScheduleResult>>[] answers)
    {
        var count = 0;

        _sender.Send(Arg.Any<SyncTInvestTradingScheduleCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var command = (SyncTInvestTradingScheduleCommand)call[0]!;
                Func<SyncTInvestTradingScheduleCommand, Task<SyncTInvestTradingScheduleResult>> answer = answers[Math.Min(count++, answers.Length - 1)];
                _sent.Writer.TryWrite(command);

                return answer(command);
            });
    }

    private void Answer(params SyncTInvestTradingScheduleResult[] results)
    {
        Answer([.. results.Select(result => (Func<SyncTInvestTradingScheduleCommand, Task<SyncTInvestTradingScheduleResult>>)(_ => Task.FromResult(result)))]);
    }

    private void Fail(Exception failure)
    {
        Answer(_ => Task.FromException<SyncTInvestTradingScheduleResult>(failure));
    }

    // The settings as the app binds them: every 60 minutes, seven days ahead; the sender is the last ISender registered, so it wins over the
    // one of MediatR.
    private async Task StartAsync(string exchange = "")
    {
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["TradingSchedule:IntervalMinutes"] = "60",
                    ["TradingSchedule:TInvest:Enabled"] = "true",
                    ["TradingSchedule:TInvest:Exchange"] = exchange,
                    ["TradingSchedule:TInvest:DaysAhead"] = "7",
                    ["TInvestApi:Token"] = "test-token"
                })
            .Build();
        _services = new ServiceCollection().AddLogging().AddInfrastructure(_configuration).AddSingleton(_sender).BuildServiceProvider();
        _service = new TradingScheduleSyncBackgroundService(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _services.GetRequiredService<IOptionsMonitor<TradingScheduleSettings>>(),
            _time,
            _logger);

        await _service.StartAsync(CancellationToken.None);
    }

    // Like a save of appsettings.json: the value changes and the configuration tells its readers.
    private void Save(string key, string? value)
    {
        _configuration[key] = value;
        _configuration.Reload();
    }

    private async Task<SyncTInvestTradingScheduleCommand> SentAsync()
    {
        return await _sent.Reader.ReadAsync().AsTask().WaitAsync(Wait);
    }

    [Test]
    public async Task A_failed_read_is_logged_and_the_next_comes_after_the_interval()
    {
        Fail(new TransientExchangeException("T-Invest is down."));
        await StartAsync();
        await SentAsync();

        TimeSpan wait = await _time.NextWaitAsync();
        _time.Advance(wait);
        SyncTInvestTradingScheduleCommand next = await SentAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(60)));
            Assert.That(next.From, Is.EqualTo(Start.AddHours(1)));
            Assert.That(_logger.Collector.GetSnapshot().Select(record => record.Level), Does.Contain(LogLevel.Warning));
        });
    }

    [Test]
    public async Task A_main_session_kept_against_the_answer_is_warned_of()
    {
        var monday = new DateOnly(year: 2026, month: 11, day: 30);
        Answer(Read with { KeptSessions = [monday] });
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord warning = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Warning);

        Assert.That(warning.Message, Does.Contain("2026-11-30"));
    }

    [Test]
    public async Task A_new_interval_applies_from_the_next_wait()
    {
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        Save("TradingSchedule:IntervalMinutes", "15");
        _time.Advance(TimeSpan.FromMinutes(60));
        await SentAsync();
        TimeSpan next = await _time.NextWaitAsync();

        Assert.That(next, Is.EqualTo(TimeSpan.FromMinutes(15)));
    }

    [Test]
    public async Task A_refusal_of_T_Invest_is_logged_with_its_code()
    {
        Fail(new ExchangeRefusedException("30003", text: null));
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord error = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Error);
        Assert.That(error.Message, Does.Contain("30003"));
    }

    [Test]
    public async Task A_rejected_token_is_logged_as_such()
    {
        Fail(new ExchangeTokenRejectedException("T-Invest does not accept the token: revoked"));
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord error = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Error);
        Assert.That(error.Message, Does.Contain("T-Invest does not accept the token"));
    }

    [Test]
    public async Task An_answer_without_a_main_session_is_logged_with_its_types()
    {
        Fail(new ExchangeAnswerUnusableException("T-Invest named no main session; the types of its intervals: regular_trading_session."));
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord error = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Error);
        Assert.That(error.Message, Does.Contain("regular_trading_session"));
    }

    [Test]
    public async Task The_first_read_comes_when_the_app_starts_from_now_and_seven_days_ahead()
    {
        await StartAsync();

        SyncTInvestTradingScheduleCommand command = await SentAsync();

        Assert.That(command, Is.EqualTo(new SyncTInvestTradingScheduleCommand(Start, Start.AddDays(7), "", Start)));
    }

    [Test]
    public async Task The_read_counts_the_shares_on_the_venue_and_warns_of_shares_elsewhere()
    {
        Answer(new SyncTInvestTradingScheduleResult(Venue, SharesOnVenue: 240, SharesElsewhere: 10, Days: 8));
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        IReadOnlyList<FakeLogRecord> records = _logger.Collector.GetSnapshot();
        Assert.Multiple(() =>
        {
            Assert.That(records.Single(record => record.Level == LogLevel.Information).Message, Does.Contain(Venue).And.Contain("240").And.Contain("10"));
            Assert.That(records.Single(record => record.Level == LogLevel.Warning).Message, Does.Contain("10"));
        });
    }

    [Test]
    public async Task The_setting_of_the_venue_goes_with_the_read()
    {
        await StartAsync(exchange: "MOEX");

        SyncTInvestTradingScheduleCommand command = await SentAsync();

        Assert.That(command.Venue, Is.EqualTo("MOEX"));
    }

    [Test]
    public async Task Without_a_venue_the_read_is_tried_again_in_a_minute()
    {
        Answer(SyncTInvestTradingScheduleResult.NoVenue, Read);
        await StartAsync();
        await SentAsync();

        TimeSpan wait = await _time.NextWaitAsync();
        _time.Advance(wait);
        SyncTInvestTradingScheduleCommand again = await SentAsync();
        TimeSpan next = await _time.NextWaitAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(again.From, Is.EqualTo(Start.AddMinutes(1)));
            Assert.That(next, Is.EqualTo(TimeSpan.FromMinutes(60)));
        });
    }
}