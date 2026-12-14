using MediatR;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;
using ProfitFox.MarketData.Application.Contracts.Instruments.Converters;
using ProfitFox.MarketData.Application.Queries.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;
using ProfitFox.MarketData.Tests.Integration.Time;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class TradePriceArchiveBackgroundServiceTests
{
    [SetUp]
    public void SetUp()
    {
        _time = new WatchedTimeProvider(Now);
        _sent = [];
        _sender = Substitute.For<ISender>();
        _sender.Send(new GetInstrumentsQuery(Exchange.Bybit), Arg.Any<CancellationToken>())
            .Returns([.. new[] { SolLinear, SolSpot, SolUsdcSpot }.Select(instrument => instrument.ToInternal())]);
        _sender.Send(Arg.Any<RebuildTradePriceDayCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var command = (RebuildTradePriceDayCommand)call[0]!;

                lock (_sent)
                {
                    _sent.Add(command);

                    // Each instrument has one day to read: its first command rebuilds it, the next finds nothing left.
                    return _sent.Count(sent => sent.InstrumentId == command.InstrumentId) == 1
                        ? RebuildTradePriceDayResult.Rebuilt
                        : RebuildTradePriceDayResult.NothingLeft;
                }
            });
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

    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 12, day: 14, hour: 3, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(600);

    private static readonly Instrument SolLinear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument SolSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL"));

    private static readonly Instrument BtcLinear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument BtcSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot());

    private static readonly Instrument EthLinear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private static readonly Instrument EthSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("ETH"));

    private static readonly Instrument SolUsdcSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL", quoteAsset: "USDC"));

    private WatchedTimeProvider _time = null!;
    private List<RebuildTradePriceDayCommand> _sent = null!;
    private ISender _sender = null!;
    private IConfigurationRoot _configuration = null!;
    private ServiceProvider? _services;
    private TradePriceArchiveBackgroundService? _service;

    // The settings as the app binds them; the sender is the last ISender registered, so it wins over the one of MediatR. Returns once
    // the service waits after its rounds.
    private async Task StartAsync(bool bybit = true, int parallelism = 1, bool waitsIdle = true)
    {
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["TradePriceArchive:Bybit:Enabled"] = bybit.ToString(),
                    ["TradePriceArchive:MegabitsPerSecond"] = "20",
                    ["TradePriceArchive:Parallelism"] = parallelism.ToString(),
                    ["TradePriceStream:LargeTradeMinTurnover"] = "25000"
                })
            .Build();
        _services = Services(_configuration);
        _service = ActivatorUtilities.CreateInstance<TradePriceArchiveBackgroundService>(_services);

        await _service.StartAsync(CancellationToken.None);

        if (waitsIdle)
        {
            Assert.That(await _time.NextWaitAsync(), Is.EqualTo(Idle));
        }
    }

    // Every command for the instruments gives what the function says for the instrument and the commands it was sent before.
    private void Answer(Func<Guid, int, RebuildTradePriceDayResult> result, params Instrument[] instruments)
    {
        _sender.Send(new GetInstrumentsQuery(Exchange.Bybit), Arg.Any<CancellationToken>()).Returns([.. instruments.Select(instrument => instrument.ToInternal())]);
        _sender.Send(Arg.Any<RebuildTradePriceDayCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var command = (RebuildTradePriceDayCommand)call[0]!;

                lock (_sent)
                {
                    _sent.Add(command);

                    return result(command.InstrumentId, _sent.Count(sent => sent.InstrumentId == command.InstrumentId) - 1);
                }
            });
    }

    private static void InterlockedMax(ref int most, int value)
    {
        int seen;

        while ((seen = Volatile.Read(ref most)) < value && Interlocked.CompareExchange(ref most, value, seen) != seen)
        {
        }
    }

    private ServiceProvider Services(IConfiguration configuration)
    {
        return new ServiceCollection()
            .AddFakeLogging()
            .AddMetrics()
            .AddInfrastructure(configuration)
            .AddSingleton(_sender)
            .AddSingleton<TimeProvider>(_time)
            .BuildServiceProvider();
    }

    [TestCase("HistoryDays", "0")]
    [TestCase("HistoryDays", "120")]
    [TestCase("MegabitsPerSecond", "0")]
    [TestCase("MegabitsPerSecond", "81")]
    [TestCase("Parallelism", "0")]
    [TestCase("Parallelism", "9")]
    public void A_setting_out_of_its_range_stops_the_app_with_a_message_that_names_it(string key, string value)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"TradePriceArchive:{key}"] = value })
            .Build();
        using ServiceProvider services = Services(configuration);

        OptionsValidationException? failure = Assert.Throws<OptionsValidationException>(
            () => _ = services.GetRequiredService<IOptions<TradePriceArchiveSettings>>().Value);

        Assert.That(failure!.Message, Does.Contain($"TradePriceArchive:{key}"));
    }

    [Test]
    public async Task A_file_that_cannot_be_read_leaves_the_other_instruments_read_in_its_round()
    {
        Answer((instrumentId, sent) => sent > 0 ? RebuildTradePriceDayResult.NothingLeft
            : instrumentId == SolLinear.Id ? RebuildTradePriceDayResult.Unreadable : RebuildTradePriceDayResult.Rebuilt, SolLinear, SolSpot);

        await StartAsync();

        Assert.That(_sent.Take(2).Select(sent => sent.InstrumentId), Is.EqualTo(new[] { SolLinear.Id, SolSpot.Id }));
    }

    [Test]
    public async Task A_change_of_the_speed_holds_the_files_read_from_then_on_while_the_round_goes()
    {
        var reading = new TaskCompletionSource<RebuildTradePriceDayResult>();
        var started = new TaskCompletionSource();
        _sender.Send(Arg.Any<RebuildTradePriceDayCommand>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                started.TrySetResult();

                return reading.Task;
            });

        try
        {
            await StartAsync(waitsIdle: false);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            _configuration["TradePriceArchive:MegabitsPerSecond"] = "5";
            _configuration.Reload();

            Assert.That(_services!.GetRequiredService<BybitArchiveBandwidth>().MegabitsPerSecond, Is.EqualTo(5));
        }
        finally
        {
            reading.SetResult(RebuildTradePriceDayResult.NothingLeft);
        }
    }

    [Test]
    public async Task Days_without_an_archive_in_a_row_do_not_stop_the_round()
    {
        Answer((_, sent) => sent < 3 ? RebuildTradePriceDayResult.NoArchive : RebuildTradePriceDayResult.NothingLeft, SolLinear, SolSpot, BtcLinear, BtcSpot);

        await StartAsync();

        Assert.That(_sent.GroupBy(sent => sent.InstrumentId).Select(sent => sent.Count()), Is.EqualTo(new[] { 4, 4, 4, 4 }));
    }

    [Test]
    public async Task An_archive_that_is_off_reads_nothing()
    {
        await StartAsync(bybit: false);

        Assert.That(_sent, Is.Empty);
    }

    [Test]
    public async Task No_more_files_than_the_parallelism_are_read_at_a_time()
    {
        var reading = new TaskCompletionSource<RebuildTradePriceDayResult>();
        var now = 0;
        var most = 0;
        _sender.Send(new GetInstrumentsQuery(Exchange.Bybit), Arg.Any<CancellationToken>())
            .Returns([.. new[] { SolLinear, SolSpot, BtcLinear, BtcSpot }.Select(instrument => instrument.ToInternal())]);
        _sender.Send(Arg.Any<RebuildTradePriceDayCommand>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                int reads = Interlocked.Increment(ref now);
                InterlockedMax(ref most, reads);
                await reading.Task;
                Interlocked.Decrement(ref now);

                return RebuildTradePriceDayResult.NothingLeft;
            });

        await StartAsync(parallelism: 2, waitsIdle: false);
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        int whileReading = Volatile.Read(ref now);
        reading.SetResult(RebuildTradePriceDayResult.NothingLeft);
        await _time.NextWaitAsync();

        Assert.Multiple(() =>
        {
            Assert.That(whileReading, Is.EqualTo(2));
            Assert.That(most, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Rounds_send_a_command_for_every_collected_instrument_until_none_is_left_and_then_wait()
    {
        await StartAsync();

        var from = new DateOnly(year: 2026, month: 9, day: 15);
        Assert.Multiple(() =>
        {
            Assert.That(
                _sent.Where(sent => sent.InstrumentId == SolLinear.Id),
                Is.EqualTo(
                    new[]
                    {
                        new RebuildTradePriceDayCommand(SolLinear.Id, from, Now, LargeTradeMinTurnover: 25_000m),
                        new RebuildTradePriceDayCommand(SolLinear.Id, from, Now, LargeTradeMinTurnover: 25_000m)
                    }));
            Assert.That(_sent.Select(sent => sent.InstrumentId).Distinct(), Is.EquivalentTo(new[] { SolLinear.Id, SolSpot.Id }));
        });
    }

    [Test]
    public async Task The_speed_of_the_settings_holds_the_archive_and_a_change_of_it_applies_from_the_next_round()
    {
        await StartAsync();
        int atStart = _services!.GetRequiredService<BybitArchiveBandwidth>().MegabitsPerSecond;

        _configuration["TradePriceArchive:MegabitsPerSecond"] = "40";
        _configuration.Reload();
        _time.Advance(Idle);
        await _time.NextWaitAsync();

        Assert.Multiple(() =>
        {
            Assert.That(atStart, Is.EqualTo(20));
            Assert.That(_services!.GetRequiredService<BybitArchiveBandwidth>().MegabitsPerSecond, Is.EqualTo(40));
        });
    }

    [Test]
    public async Task Three_files_in_a_row_that_cannot_be_read_stop_the_round_until_the_idle_wait()
    {
        Answer((_, _) => RebuildTradePriceDayResult.Unreadable, SolLinear, SolSpot, BtcLinear, BtcSpot);

        await StartAsync();

        Assert.That(_sent, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task Three_files_that_cannot_be_read_with_instruments_that_had_nothing_to_read_between_them_stop_the_round()
    {
        // Parallelism 1: the instruments go in the order of the catalog; the ones with nothing left do not ask the archive.
        Instrument[] failing = [SolLinear, BtcLinear, EthLinear];
        Answer(
            (instrumentId, sent) => sent > 0 ? RebuildTradePriceDayResult.NothingLeft
                : failing.Any(instrument => instrument.Id == instrumentId) ? RebuildTradePriceDayResult.Unreadable
                : instrumentId == EthSpot.Id ? RebuildTradePriceDayResult.Rebuilt : RebuildTradePriceDayResult.NothingLeft,
            SolLinear,
            SolSpot,
            BtcLinear,
            BtcSpot,
            EthLinear,
            EthSpot);

        await StartAsync();

        Assert.That(_sent.Select(sent => sent.InstrumentId), Is.EqualTo(new[] { SolLinear.Id, SolSpot.Id, BtcLinear.Id, BtcSpot.Id, EthLinear.Id }));
    }
}