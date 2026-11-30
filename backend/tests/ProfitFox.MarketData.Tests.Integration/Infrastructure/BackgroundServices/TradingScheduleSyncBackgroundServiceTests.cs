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
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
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
        _selected = Venue;
        _sender.Send(Arg.Any<GetTInvestScheduleVenueQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<TInvestScheduleVenue?>(
                ((GetTInvestScheduleVenueQuery)call[0]!).Setting is { Length: > 0 } setting
                    ? new TInvestScheduleVenue(setting, SharesOnVenue: 0, SharesElsewhere: 240)
                    : new TInvestScheduleVenue(_selected, SharesOnVenue: 240, SharesElsewhere: 0)));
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

    // The venue of most shares of the catalog, which the service asks for before each read and while it waits.
    private string _selected = null!;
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

    // Lets the waits of the service pass one by one, as it checks the venue every minute, until it sends its next read; with how long they
    // lasted together. After a wait the service either reads or waits again, and it sends a read before it starts the wait after it.
    private async Task<(SyncTInvestTradingScheduleCommand Read, TimeSpan Waited)> NextReadAsync()
    {
        TimeSpan waited = TimeSpan.Zero;

        while (true)
        {
            TimeSpan wait = await _time.NextWaitAsync();
            waited += wait;
            _time.Advance(wait);

            await Task.WhenAny(_sent.Reader.WaitToReadAsync().AsTask(), _time.WaitStartedAsync()).WaitAsync(Wait);

            if (_sent.Reader.TryRead(out SyncTInvestTradingScheduleCommand? read))
            {
                return (read, waited);
            }
        }
    }

    [Test]
    public async Task A_change_of_the_venue_of_most_shares_is_read_at_once()
    {
        await StartAsync();
        await SentAsync();

        _selected = "MOEX";
        (SyncTInvestTradingScheduleCommand next, TimeSpan wait) = await NextReadAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(next.From, Is.EqualTo(Start.AddMinutes(1)));
            Assert.That(_logger.Collector.GetSnapshot().Select(record => record.Message), Has.Some.Contain("MOEX"));
        });
    }

    [Test]
    public async Task A_failed_read_is_logged_and_the_next_comes_after_the_interval()
    {
        Fail(new TransientExchangeException("T-Invest is down."));
        await StartAsync();
        await SentAsync();

        (SyncTInvestTradingScheduleCommand next, TimeSpan wait) = await NextReadAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(60)));
            Assert.That(next.From, Is.EqualTo(Start.AddHours(1)));
            Assert.That(_logger.Collector.GetSnapshot().Select(record => record.Level), Does.Contain(LogLevel.Warning));
        });
    }

    [Test]
    public async Task A_failed_read_of_a_new_venue_is_not_read_again_before_the_interval()
    {
        // A venue that fails is read again after the interval, as any failed read, not every minute.
        await StartAsync();
        await SentAsync();
        _selected = "MOEX";
        Fail(new TransientExchangeException("T-Invest is down."));
        await NextReadAsync();

        (SyncTInvestTradingScheduleCommand _, TimeSpan wait) = await NextReadAsync();

        Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(60)));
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

        Save("TradingSchedule:IntervalMinutes", "15");
        (_, TimeSpan first) = await NextReadAsync();
        (_, TimeSpan next) = await NextReadAsync();

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(TimeSpan.FromMinutes(60)));
            Assert.That(next, Is.EqualTo(TimeSpan.FromMinutes(15)));
        });
    }

    [Test]
    public async Task A_new_setting_of_the_venue_is_read_at_once()
    {
        await StartAsync();
        await SentAsync();

        Save("TradingSchedule:TInvest:Exchange", "MOEX");
        (SyncTInvestTradingScheduleCommand next, TimeSpan wait) = await NextReadAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(next.Venue, Is.EqualTo("MOEX"));
        });
    }

    [Test]
    public async Task A_read_ahead_T_Invest_told_short_is_warned_of_with_the_days_not_told_yet()
    {
        Answer(Read with { Untold = [new DateOnly(year: 2026, month: 12, day: 5), new DateOnly(year: 2026, month: 12, day: 6)] });
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord warning = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Warning);

        Assert.That(warning.Message, Does.Contain("2026-12-05").And.Contain("2026-12-06"));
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

        Assert.That(command, Is.EqualTo(new SyncTInvestTradingScheduleCommand(Start, Start.AddDays(7), "", Start, ReadsAhead: true)));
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
    public async Task The_same_venue_is_read_again_after_the_interval()
    {
        await StartAsync();
        await SentAsync();

        (_, TimeSpan wait) = await NextReadAsync();

        Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(60)));
    }

    [Test]
    public async Task The_setting_of_the_venue_goes_with_the_read()
    {
        await StartAsync(exchange: "MOEX");

        SyncTInvestTradingScheduleCommand command = await SentAsync();

        Assert.That(command.Venue, Is.EqualTo("MOEX"));
    }

    [Test]
    public async Task Weekdays_saved_without_a_main_session_and_without_a_check_are_warned_of()
    {
        Answer(Read with { UncheckedWeekdays = [new DateOnly(year: 2026, month: 12, day: 31)] });
        await StartAsync();
        await SentAsync();
        await _time.NextWaitAsync();

        FakeLogRecord warning = _logger.Collector.GetSnapshot().Single(record => record.Level == LogLevel.Warning);

        Assert.That(warning.Message, Does.Contain("2026-12-31"));
    }

    [Test]
    public async Task Without_a_venue_the_read_is_tried_again_in_a_minute()
    {
        Answer(SyncTInvestTradingScheduleResult.NoVenue, Read);
        await StartAsync();
        await SentAsync();

        (SyncTInvestTradingScheduleCommand again, TimeSpan wait) = await NextReadAsync();
        (_, TimeSpan next) = await NextReadAsync();

        Assert.Multiple(() =>
        {
            Assert.That(wait, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(again.From, Is.EqualTo(Start.AddMinutes(1)));
            Assert.That(next, Is.EqualTo(TimeSpan.FromMinutes(60)));
        });
    }
}