using Bybit.Net;
using Bybit.Net.Clients;
using Bybit.Net.Objects.Options;

using MediatR;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.Core;

using ProfitFox.MarketData.Application.Commands.TradePrices.AddTradePriceCoverage;
using ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;
using ProfitFox.MarketData.Application.Commands.TradePrices.SaveLargeTrades;
using ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;
using ProfitFox.MarketData.Application.Contracts.Instruments.Converters;
using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Application.Queries.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;
using ProfitFox.MarketData.Tests.Integration.Sockets;
using ProfitFox.MarketData.Tests.Integration.Time;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

using IMeterFactory = System.Diagnostics.Metrics.IMeterFactory;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class TradePriceStreamBackgroundServiceTests
{
    [SetUp]
    public void SetUp()
    {
        _time = new WatchedTimeProvider(Start);
        _saved = [];
        _large = [];
        _covered = [];
        _sent = [];
        _sender = Substitute.For<ISender>();
        BybitHas(SolLinear, SolSpot);
        _sender.Send(Arg.Any<SaveTradePriceMinutesCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<BuildTradePricePeriodCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<SaveLargeTradesCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<AddTradePriceCoverageCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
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

    // The service starts at 14:04:59; its first second is 14:05:00, and the minute of 14:05 is saved at 14:06:05.
    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 4, second: 59, TimeSpan.Zero);

    private static readonly DateTimeOffset Minute = Start.AddSeconds(1);

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static readonly Instrument SolLinear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument SolSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL"));

    private static readonly Instrument SolUsdcSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL", quoteAsset: "USDC"));

    private static readonly Instrument SolPerp = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateUsdcPerpetual("SOL"));

    private static readonly Instrument SolFutures = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateFutures("SOL"));

    private WatchedTimeProvider _time = null!;
    private List<SaveTradePriceMinutesCommand> _saved = null!;

    // The large orders saved, and when.
    private List<LargeTrade> _large = null!;

    // The ranges of minutes added to the coverage.
    private List<CoveredMinutes> _covered = null!;

    // The saves of minutes and the builds, in the order they were sent.
    private List<object> _sent = null!;
    private ISender _sender = null!;
    private ServiceProvider? _services;
    private TradePriceStreamBackgroundService? _service;

    // The settings as the app binds them; the sender is the last ISender registered, so it wins over the one of MediatR.
    private async Task StartAsync(bool bybit = true)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TradePriceStream:Bybit:Enabled"] = bybit.ToString() })
            .Build();
        _services = Services(configuration);
        _service = ActivatorUtilities.CreateInstance<TradePriceStreamBackgroundService>(_services);

        await _service.StartAsync(CancellationToken.None);
        await WaitStartedAsync();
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

    private void BybitHas(params Instrument[] instruments)
    {
        _sender.Send(new GetInstrumentsQuery(Exchange.Bybit), Arg.Any<CancellationToken>())
            .Returns([.. instruments.Select(instrument => instrument.ToInternal())]);
    }

    // Waits until the service starts its wait of the next second: what it does at a second is over by then.
    private async Task WaitStartedAsync()
    {
        while (await _time.NextWaitAsync() != Second)
        {
        }
    }

    private async Task PassUntilAsync(DateTimeOffset time)
    {
        while (_time.GetUtcNow() < time)
        {
            _time.Advance(Second);
            await WaitStartedAsync();
        }
    }

    private IBybitTradeListener Listener => _services!.GetRequiredService<IBybitTradeListener>();

    private MetricCollector<T> Collect<T>(string name) where T : struct
    {
        return new MetricCollector<T>(_services!.GetRequiredService<IMeterFactory>(), TradePriceMetrics.MeterName, name);
    }

    private static long Sum(MetricCollector<long> counter)
    {
        return counter.GetMeasurementSnapshot().Sum(measurement => measurement.Value);
    }

    private void Trade(Instrument instrument, DateTimeOffset time, decimal price, decimal size, bool bought)
    {
        var listing = (BybitListedInstrument)instrument.Listing;
        _services!.GetRequiredService<IBybitTradeListener>().Traded(new BybitStreamTrade(listing.Category, listing.Symbol, time, price, size, bought));
    }

    private Task Saved(CallInfo call)
    {
        if (call[0] is SaveTradePriceMinutesCommand save)
        {
            _saved.Add(save);
        }

        if (call[0] is SaveLargeTradesCommand large)
        {
            _large.AddRange(large.Trades);
        }

        if (call[0] is AddTradePriceCoverageCommand coverage)
        {
            _covered.AddRange(coverage.Covered);
        }

        if (call[0] is SaveTradePriceMinutesCommand or BuildTradePricePeriodCommand)
        {
            _sent.Add(call[0]!);
        }

        return Task.CompletedTask;
    }

    [TestCase("LateSeconds", "0")]
    [TestCase("LateSeconds", "31")]
    [TestCase("KeepMinutes", "1")]
    [TestCase("KeepMinutes", "61")]
    [TestCase("LargeTradeMinTurnover", "0")]
    public void A_setting_out_of_its_range_stops_the_app_with_a_message_that_names_it(string key, string value)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"TradePriceStream:{key}"] = value })
            .Build();
        using ServiceProvider services = Services(configuration);

        OptionsValidationException? failure = Assert.Throws<OptionsValidationException>(
            () => _ = services.GetRequiredService<IOptions<TradePriceStreamSettings>>().Value);

        Assert.That(failure!.Message, Does.Contain($"TradePriceStream:{key}"));
    }

    [Test]
    public async Task A_broken_connection_leaves_its_minute_not_covered_and_the_minute_after_its_return_covered()
    {
        await StartAsync();
        Listener.Heard(BybitCategory.Linear, ["SOLUSDT"], Start);
        await PassUntilAsync(Minute.AddSeconds(20));
        Listener.Lost(BybitCategory.Linear, ["SOLUSDT"]);
        await PassUntilAsync(Minute.AddSeconds(40));
        Listener.Heard(BybitCategory.Linear, ["SOLUSDT"], _time.GetUtcNow());

        await PassUntilAsync(Minute.AddMinutes(2).AddSeconds(5));

        Assert.That(CoveredMinutes.Merge(_covered), Is.EqualTo(new[] { new CoveredMinutes(SolLinear.Id, Minute.AddMinutes(1), Minute.AddMinutes(2)) }));
    }

    [Test]
    public async Task A_collection_that_is_off_builds_no_hour_and_no_day()
    {
        var midnight = new DateTimeOffset(Minute.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        _time.SetUtcNow(midnight.AddMinutes(-1).AddSeconds(-1));
        await StartAsync(bybit: false);

        await PassUntilAsync(midnight.AddSeconds(5));

        Assert.That(_sent.OfType<BuildTradePricePeriodCommand>(), Is.Empty);
    }

    [Test]
    public async Task A_collection_that_is_off_leaves_the_buy_volume_of_the_candles_as_it_was()
    {
        await StartAsync(bybit: false);
        await using FakeBybitSocketServer server = await FakeBybitSocketServer.StartAsync();
        using var socket = new BybitSocketClient(
            Options.Create(
                new BybitSocketOptions
                {
                    Environment = BybitEnvironment.CreateCustom("fake", BybitEnvironment.Live.RestBaseAddress, server.Address),
                    SocketIndividualSubscriptionCombineTarget = 100
                }),
            NullLoggerFactory.Instance);
        var candles = new BybitCandleStreamClient(socket, _time, NullLogger<BybitCandleStreamClient>.Instance, Listener);
        var closed = new TaskCompletionSource<Candle>(TaskCreationOptions.RunContinuationsAsynchronously);
        await candles.SubscribeAsync(BybitCategory.Linear, ["SOLUSDT"], (_, candle) => closed.TrySetResult(candle), (_, _) => { }, CancellationToken.None);

        await server.PushAsync(
            "/v5/public/linear",
            "publicTrade.SOLUSDT",
            FakeBybitSocketServer.Trade("SOLUSDT", Minute, "Buy", quantity: 2m, price: 58m),
            FakeBybitSocketServer.Trade("SOLUSDT", Minute.AddSeconds(1), "Sell", quantity: 1m, price: 58m));
        await server.PushAsync(
            "/v5/public/linear",
            "kline.1.SOLUSDT",
            FakeBybitSocketServer.Kline(Minute, open: 58m, high: 58m, low: 58m, close: 58m, volume: 3m, turnover: 174m));

        Assert.That((await closed.Task.WaitAsync(TimeSpan.FromSeconds(5))).BuyVolume, Is.EqualTo(2m));
    }

    [Test]
    public async Task A_collection_that_is_off_saves_no_minute_and_no_large_order()
    {
        await StartAsync(bybit: false);

        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 1000m, bought: true);
        await PassUntilAsync(Minute.AddMinutes(2).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.Empty);
            Assert.That(_large, Is.Empty);
        });
    }

    [Test]
    public async Task A_large_order_is_saved_within_two_seconds_of_its_coming_and_a_small_one_only_in_its_minute()
    {
        await StartAsync();
        await PassUntilAsync(Minute.AddSeconds(10));

        // Both come at 14:05:10, made at 14:05:10.500: 9 990 and 25 000 USDT.
        Trade(SolLinear, Minute.AddSeconds(10.5), price: 50m, size: 199.8m, bought: false);
        Trade(SolLinear, Minute.AddSeconds(10.5), price: 50m, size: 300m, bought: true);
        Trade(SolLinear, Minute.AddSeconds(10.5), price: 50m, size: 200m, bought: true);
        await PassUntilAsync(Minute.AddSeconds(12));
        LargeTrade[] saved = [.. _large];
        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(
                saved,
                Is.EqualTo(new[] { new LargeTrade(SolLinear.Id, Minute.AddSeconds(10.5), TradeSide.Buy, price: 50m, volume: 500m, turnover: 25_000m, fills: 2) }));
            Assert.That(
                _saved.Single().Minutes.Single().Rows,
                Is.EqualTo(new[] { new TradePriceRow(price: 50m, buyVolume: 500m, sellVolume: 199.8m, buyCount: 2, sellCount: 1) }));
        });
    }

    [Test]
    public async Task A_large_order_is_saved_within_two_seconds_while_a_build_of_an_hour_waits_on_storage()
    {
        var building = new TaskCompletionSource();
        _sender.Send(Arg.Any<BuildTradePricePeriodCommand>(), Arg.Any<CancellationToken>()).Returns(building.Task);

        try
        {
            // The first build waits from 14:05:05 on.
            await StartAsync();
            await PassUntilAsync(Minute.AddSeconds(10));
            Trade(SolLinear, Minute.AddSeconds(10.5), price: 50m, size: 500m, bought: true);

            await PassUntilAsync(Minute.AddSeconds(12));

            Assert.That(_large.Select(trade => trade.Time), Is.EqualTo(new[] { Minute.AddSeconds(10.5) }));
        }
        finally
        {
            building.SetResult();
        }
    }

    [Test]
    public async Task A_late_trade_of_a_minute_the_run_before_saved_is_not_saved_again_by_a_start()
    {
        // The service starts at 14:05:20; a trade of 14:04 comes late, the minute was saved by the run before.
        _time.SetUtcNow(Minute.AddSeconds(20));
        await StartAsync();
        Trade(SolLinear, Minute.AddSeconds(-10), price: 58.10m, size: 1m, bought: true);

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        Assert.That(_saved.SelectMany(save => save.Minutes), Is.Empty);
    }

    [Test]
    public async Task A_minute_is_saved_late_seconds_after_its_end_with_its_rows_by_price()
    {
        await StartAsync();
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        Trade(SolLinear, Minute.AddSeconds(20), price: 58.10m, size: 1.5m, bought: false);

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(4));
        int early = _saved.Count;
        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        TradePriceMinute minute = _saved.Single().Minutes.Single();
        Assert.Multiple(() =>
        {
            Assert.That(early, Is.Zero);
            Assert.That(minute.InstrumentId, Is.EqualTo(SolLinear.Id));
            Assert.That(minute.Time, Is.EqualTo(Minute));
            Assert.That(minute.Rows, Is.EqualTo(new[] { new TradePriceRow(price: 58.10m, buyVolume: 2m, sellVolume: 1.5m, buyCount: 1, sellCount: 1) }));
        });
    }

    [Test]
    public async Task A_minute_step_held_by_a_build_longer_than_keep_minutes_loses_no_minute_and_no_coverage()
    {
        // The first build of the start waits on storage from 14:05:05 to 14:20:30.
        var building = new TaskCompletionSource();
        var builds = 0;
        _sender.Send(Arg.Any<BuildTradePricePeriodCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => Interlocked.Increment(ref builds) == 1 ? building.Task : Saved(call));
        await StartAsync();
        Listener.Heard(BybitCategory.Linear, ["SOLUSDT"], Start);

        try
        {
            for (var minute = 0; minute < 15; minute++)
            {
                Trade(SolLinear, Minute.AddMinutes(minute).AddSeconds(30), price: 58m, size: 1m, bought: true);
                await PassUntilAsync(Minute.AddMinutes(minute + 1));
            }

            await PassUntilAsync(Minute.AddMinutes(15).AddSeconds(30));
        }
        finally
        {
            building.SetResult();
        }

        await PassUntilAsync(Minute.AddMinutes(17).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(
                _saved.SelectMany(save => save.Minutes).Select(minute => minute.Time),
                Is.EquivalentTo(Enumerable.Range(start: 0, count: 15).Select(minute => Minute.AddMinutes(minute))));
            Assert.That(CoveredMinutes.Merge(_covered), Is.EqualTo(new[] { new CoveredMinutes(SolLinear.Id, Minute, Minute.AddMinutes(17)) }));
        });
    }

    [Test]
    public async Task A_minute_whose_saves_fail_longer_than_keep_minutes_is_dropped_and_logged()
    {
        _sender.Send(Arg.Any<SaveTradePriceMinutesCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => _time.GetUtcNow() < Minute.AddMinutes(12) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Saved(call));
        await StartAsync();
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        Trade(SolLinear, Minute.AddMinutes(2).AddSeconds(10), price: 58.20m, size: 1m, bought: true);

        // The minute of 14:05 ends at 14:06; at 14:16:05 its saves have failed for more than ten minutes.
        await PassUntilAsync(Minute.AddMinutes(12).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(_saved.SelectMany(save => save.Minutes).Select(minute => minute.Time), Is.EqualTo(new[] { Minute.AddMinutes(2) }));
            Assert.That(
                _services!.GetFakeLogCollector().GetSnapshot().Count(log => log.Level == LogLevel.Error && log.Message.Contains("dropped")),
                Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_range_of_coverage_whose_addition_fails_longer_than_keep_minutes_is_dropped_and_logged()
    {
        _sender.Send(Arg.Any<AddTradePriceCoverageCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => _time.GetUtcNow() < Minute.AddMinutes(13) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Saved(call));
        await StartAsync();
        Listener.Heard(BybitCategory.Linear, ["SOLUSDT"], Start);

        // The minute of 14:05 is covered from 14:06:05 on; at 14:18:05 its addition has failed for more than ten minutes.
        await PassUntilAsync(Minute.AddMinutes(13).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(CoveredMinutes.Merge(_covered).Single().From, Is.GreaterThan(Minute));
            Assert.That(
                _services!.GetFakeLogCollector()
                    .GetSnapshot()
                    .Count(log => log.Level == LogLevel.Error && log.Message.Contains("coverage") && log.Message.Contains("dropped")),
                Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task A_save_that_fails_is_counted_in_the_metrics()
    {
        _sender.Send(Arg.Any<SaveTradePriceMinutesCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => _time.GetUtcNow() < Minute.AddMinutes(2) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Saved(call));
        await StartAsync();
        using MetricCollector<long> failures = Collect<long>("profitfox.tradeprice.save.failures");
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        Assert.That(Sum(failures), Is.EqualTo(1));
    }

    [Test]
    public async Task A_start_builds_the_ended_hours_of_its_day_and_of_the_day_before_and_that_day()
    {
        // The service stopped at 14:59:58 and starts at 15:00:20: the hour of 14:00 was not built. The builds go from 15:01:05 on.
        _time.SetUtcNow(Minute.AddMinutes(55).AddSeconds(20));
        await StartAsync();

        await PassUntilAsync(Minute.AddMinutes(59).AddSeconds(5));

        BuildTradePricePeriodCommand[] builds = [.. _sent.OfType<BuildTradePricePeriodCommand>()];
        DateTimeOffset yesterday = new DateTimeOffset(Minute.UtcDateTime.Date, TimeSpan.Zero).AddDays(-1);
        Assert.That(
            builds,
            Is.EqualTo(
                [
                    .. Enumerable.Range(start: 0, count: 24).Select(hour => new BuildTradePricePeriodCommand(TradePricePeriod.Hour, yesterday.AddHours(hour))),
                    new BuildTradePricePeriodCommand(TradePricePeriod.Day, yesterday),
                    .. Enumerable.Range(start: 0, count: 15).Select(hour => new BuildTradePricePeriodCommand(TradePricePeriod.Hour, yesterday.AddDays(1).AddHours(hour)))
                ]));
    }

    [Test]
    public async Task A_start_builds_twelve_periods_a_minute_in_their_order_and_an_hour_that_ends_after_them()
    {
        // 15:00:20: 24 hours of the day before, that day and 15 hours of today wait, 40 builds.
        _time.SetUtcNow(Minute.AddMinutes(55).AddSeconds(20));
        await StartAsync();
        var waiting = new List<int>();

        for (var step = 1; step <= 4; step++)
        {
            await PassUntilAsync(Minute.AddMinutes(55 + step).AddSeconds(5));
            waiting.Add(_sent.OfType<BuildTradePricePeriodCommand>().Count());
        }

        BuildTradePricePeriodCommand[] builds = [.. _sent.OfType<BuildTradePricePeriodCommand>()];
        DateTimeOffset yesterday = new DateTimeOffset(Minute.UtcDateTime.Date, TimeSpan.Zero).AddDays(-1);
        Assert.Multiple(() =>
        {
            Assert.That(waiting, Is.EqualTo(new[] { 12, 24, 36, 40 }));
            Assert.That(builds[23], Is.EqualTo(new BuildTradePricePeriodCommand(TradePricePeriod.Hour, yesterday.AddHours(23))));
            Assert.That(builds[24], Is.EqualTo(new BuildTradePricePeriodCommand(TradePricePeriod.Day, yesterday)));
            Assert.That(builds[^1], Is.EqualTo(new BuildTradePricePeriodCommand(TradePricePeriod.Hour, yesterday.AddDays(1).AddHours(14))));
        });
    }

    [Test]
    public async Task A_start_leaves_its_minute_not_covered_and_the_minutes_after_it_covered()
    {
        // The service starts at 14:05:20, and the stream hears SOLUSDT from then on.
        _time.SetUtcNow(Minute.AddSeconds(20));
        await StartAsync();
        Listener.Heard(BybitCategory.Linear, ["SOLUSDT"], _time.GetUtcNow());

        await PassUntilAsync(Minute.AddMinutes(3).AddSeconds(5));

        Assert.That(CoveredMinutes.Merge(_covered), Is.EqualTo(new[] { new CoveredMinutes(SolLinear.Id, Minute.AddMinutes(1), Minute.AddMinutes(3)) }));
    }

    [Test]
    public async Task An_hour_is_built_once_its_last_minute_is_saved_and_a_day_once_its_last_hour_is_built()
    {
        // The service starts at 23:58:59; the minute of 23:59 is saved at 00:00:05.
        var midnight = new DateTimeOffset(Minute.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        _time.SetUtcNow(midnight.AddMinutes(-1).AddSeconds(-1));
        await StartAsync();
        Trade(SolLinear, midnight.AddSeconds(-50), price: 58.10m, size: 2m, bought: true);

        // The builds the start asked for go first, twelve a minute; the hour and the day that end at midnight come after them.
        await PassUntilAsync(midnight.AddSeconds(4));
        int before = _sent.Count;
        await PassUntilAsync(midnight.AddMinutes(4).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(_sent[before], Is.TypeOf<SaveTradePriceMinutesCommand>());
            Assert.That(
                _sent.OfType<BuildTradePricePeriodCommand>().TakeLast(2),
                Is.EqualTo(
                    new object[]
                    {
                        new BuildTradePricePeriodCommand(TradePricePeriod.Hour, midnight.AddHours(-1)),
                        new BuildTradePricePeriodCommand(TradePricePeriod.Day, midnight.AddDays(-1))
                    }));
        });
    }

    [Test]
    public async Task An_hour_whose_minutes_are_not_saved_is_built_only_after_they_are()
    {
        DateTimeOffset hour = Minute.AddMinutes(55);
        _sender.Send(Arg.Any<SaveTradePriceMinutesCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => _time.GetUtcNow() < hour.AddMinutes(2) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Saved(call));
        _time.SetUtcNow(hour.AddMinutes(-1).AddSeconds(-1));
        await StartAsync();
        Trade(SolLinear, hour.AddSeconds(-50), price: 58.10m, size: 2m, bought: true);

        await PassUntilAsync(hour.AddMinutes(1).AddSeconds(5));
        int whileFailing = _sent.OfType<BuildTradePricePeriodCommand>().Count(build => build.Time == hour.AddHours(-1));

        // The builds the start asked for go first, twelve a minute.
        await PassUntilAsync(hour.AddMinutes(4).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(whileFailing, Is.Zero);
            Assert.That(_sent.OfType<BuildTradePricePeriodCommand>().Last(), Is.EqualTo(new BuildTradePricePeriodCommand(TradePricePeriod.Hour, hour.AddHours(-1))));
            Assert.That(_sent.OfType<BuildTradePricePeriodCommand>().Count(build => build.Time == hour.AddHours(-1)), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Minutes_whose_saves_fail_for_two_minutes_are_all_saved_together_after_that()
    {
        _sender.Send(Arg.Any<SaveTradePriceMinutesCommand>(), Arg.Any<CancellationToken>())
            .Returns(call => _time.GetUtcNow() < Minute.AddMinutes(3) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Saved(call));
        await StartAsync();
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(10));
        Trade(SolLinear, Minute.AddMinutes(1).AddSeconds(10), price: 58.20m, size: 1m, bought: false);
        await PassUntilAsync(Minute.AddMinutes(2).AddSeconds(10));
        Trade(SolLinear, Minute.AddMinutes(2).AddSeconds(10), price: 58.30m, size: 3m, bought: true);

        await PassUntilAsync(Minute.AddMinutes(3).AddSeconds(5));

        Assert.That(
            _saved.Single().Minutes.Select(minute => minute.Time),
            Is.EquivalentTo(new[] { Minute, Minute.AddMinutes(1), Minute.AddMinutes(2) }));
    }

    [Test]
    public async Task Only_the_listed_perpetual_contracts_and_spot_pairs_quoted_in_USDT_are_collected()
    {
        BybitHas(SolLinear, SolSpot, SolUsdcSpot, SolPerp, SolFutures);
        await StartAsync();

        foreach (Instrument instrument in new[] { SolLinear, SolSpot, SolUsdcSpot, SolPerp, SolFutures })
        {
            Trade(instrument, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        }

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        Assert.That(_saved.Single().Minutes.Select(minute => minute.InstrumentId), Is.EquivalentTo(new[] { SolLinear.Id, SolSpot.Id }));
    }

    [Test]
    public async Task The_trades_counted_the_minutes_and_rows_saved_the_large_orders_and_how_late_a_minute_is_saved_are_in_the_metrics()
    {
        await StartAsync();
        using MetricCollector<long> trades = Collect<long>("profitfox.tradeprice.trades");
        using MetricCollector<long> minutes = Collect<long>("profitfox.tradeprice.minutes.saved");
        using MetricCollector<long> rows = Collect<long>("profitfox.tradeprice.rows.saved");
        using MetricCollector<long> large = Collect<long>("profitfox.tradeprice.large.saved");
        using MetricCollector<double> delay = Collect<double>("profitfox.tradeprice.minute.delay");
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        Trade(SolLinear, Minute.AddSeconds(10), price: 58.20m, size: 1000m, bought: true);
        Trade(SolSpot, Minute.AddSeconds(20), price: 58.10m, size: 1m, bought: false);

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(Sum(trades), Is.EqualTo(3));
            Assert.That(Sum(minutes), Is.EqualTo(2));
            Assert.That(Sum(rows), Is.EqualTo(3));
            Assert.That(Sum(large), Is.EqualTo(1));
            Assert.That(delay.GetMeasurementSnapshot().Select(measurement => measurement.Value), Is.EqualTo(new[] { 5.0, 5.0 }));
        });
    }
}