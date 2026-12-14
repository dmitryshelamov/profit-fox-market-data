using System.Collections.Concurrent;
using System.Threading.Channels;

using MediatR;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.Core;

using ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMapColumns;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMinutes;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookWalls;
using ProfitFox.MarketData.Application.Contracts.Instruments.Converters;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Application.Queries.Instruments;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Tests.Integration.Time;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

using IMeterFactory = System.Diagnostics.Metrics.IMeterFactory;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class OrderBookStreamBackgroundServiceTests
{
    [SetUp]
    public void SetUp()
    {
        _stream = new StreamStub();
        _time = new WatchedTimeProvider(Start);
        _waits = [];
        _samples = new ConcurrentQueue<(Guid, OrderBookSample)>();
        _saved = Channel.CreateUnbounded<SaveOrderBookMinutesCommand>();
        _savedWalls = Channel.CreateUnbounded<SaveOrderBookWallsCommand>();
        _maps = new ConcurrentQueue<object>();
        _stored = [];
        _sender = Substitute.For<ISender>();
        BybitHas(Btc, Eth);
        _sender.Send(Arg.Any<GetOpenOrderBookWallsQuery>(), Arg.Any<CancellationToken>()).Returns(_ => _stored);

        // Every save of minutes and of walls is recorded.
        _sender.Send(Arg.Any<SaveOrderBookMinutesCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<SaveOrderBookWallsCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<SaveOrderBookMapColumnsCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
        _sender.Send(Arg.Any<BuildOrderBookMapColumnsCommand>(), Arg.Any<CancellationToken>()).Returns(Saved);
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

    // The first pass over the books is at 09:00:00, a second after the start.
    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 8, minute: 59, second: 59, TimeSpan.Zero);

    private static readonly DateTimeOffset Minute = Start.AddSeconds(1);

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Save = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument BtcSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot());

    private static readonly Instrument BtcPerp = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateUsdcPerpetual());

    private static readonly Instrument BtcFutures = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateFutures());

    private static readonly Instrument Delisted = Delist(InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("LUNA")));

    private StreamStub _stream = null!;
    private WatchedTimeProvider _time = null!;
    private List<TimeSpan> _waits = null!;
    private ConcurrentQueue<(Guid InstrumentId, OrderBookSample Sample)> _samples = null!;
    private DateTimeOffset _refreshDue;
    private DateTimeOffset _saveDue;
    private Channel<SaveOrderBookMinutesCommand> _saved = null!;
    private Channel<SaveOrderBookWallsCommand> _savedWalls = null!;

    // The saves and builds of the map, in the order they were sent.
    private ConcurrentQueue<object> _maps = null!;
    private IReadOnlyList<StoredWall> _stored = null!;
    private ISender _sender = null!;
    private IConfigurationRoot _configuration = null!;
    private ServiceProvider? _services;
    private OrderBookStreamBackgroundService? _service;

    // The settings as the app binds them; the sender is the last ISender registered, so it wins over the one of MediatR. The first
    // read of the catalog is over when this returns.
    private async Task StartAsync(bool bybit = true, int depth = 1000)
    {
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["OrderBookStream:RefreshSeconds"] = "60",
                    ["OrderBookStream:Depth"] = depth.ToString(),
                    ["OrderBookStream:Bybit:Enabled"] = bybit.ToString()
                })
            .Build();
        _services = Services(_configuration);
        _service = ActivatorUtilities.CreateInstance<OrderBookStreamBackgroundService>(_services);
        _service.Sampled += (instrumentId, sample) => _samples.Enqueue((instrumentId, sample));

        await _service.StartAsync(CancellationToken.None);
        await WaitStartedAsync(Refresh);
        await WaitStartedAsync(Second);
        await WaitStartedAsync(Save);
        _refreshDue = _time.GetUtcNow() + Refresh;
        _saveDue = _time.GetUtcNow() + Save;
    }

    private ServiceProvider Services(IConfiguration configuration)
    {
        return new ServiceCollection()
            .AddFakeLogging()
            .AddMetrics()
            .AddInfrastructure(configuration)
            .AddSingleton(_sender)
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton<IBybitOrderBookStreamClient>(_stream)
            .BuildServiceProvider();
    }

    // Like a save of appsettings.json: the value changes and the configuration tells its readers.
    private void Change(string key, string value)
    {
        _configuration[key] = value;
        _configuration.Reload();
    }

    private void BybitHas(params Instrument[] instruments)
    {
        _sender.Send(new GetInstrumentsQuery(Exchange.Bybit), Arg.Any<CancellationToken>())
            .Returns([.. instruments.Select(instrument => instrument.ToInternal())]);
    }

    // Waits until the service starts a wait of this length; the waits of other lengths it started meanwhile are kept for their turn.
    private async Task WaitStartedAsync(TimeSpan length)
    {
        while (!_waits.Remove(length))
        {
            _waits.Add(await _time.NextWaitAsync());
        }
    }

    // Lets the seconds pass one at a time and returns once the pass over the books of each is over, and the read of the catalog and
    // the save when one was due: the saves are 5 seconds apart from the start, at 09:00:04, 09:00:09 and so on.
    private async Task PassSecondsAsync(int count = 1)
    {
        for (var second = 0; second < count; second++)
        {
            _time.Advance(Second);
            await WaitStartedAsync(Second);

            if (_time.GetUtcNow() >= _refreshDue)
            {
                await WaitStartedAsync(Refresh);
                _refreshDue = _time.GetUtcNow() + Refresh;
            }

            if (_time.GetUtcNow() >= _saveDue)
            {
                await WaitStartedAsync(Save);
                _saveDue = _time.GetUtcNow() + Save;
            }
        }
    }

    private Task Saved(CallInfo call)
    {
        if (call[0] is SaveOrderBookMinutesCommand command)
        {
            _saved.Writer.TryWrite(command);
        }

        if (call[0] is SaveOrderBookWallsCommand walls)
        {
            _savedWalls.Writer.TryWrite(walls);
        }

        if (call[0] is SaveOrderBookMapColumnsCommand or BuildOrderBookMapColumnsCommand)
        {
            _maps.Enqueue(call[0]!);
        }

        return Task.CompletedTask;
    }

    // The saves of walls sent since the last time, the walls of each.
    private List<IReadOnlyCollection<Wall>> TakeSavedWalls()
    {
        var saved = new List<IReadOnlyCollection<Wall>>();

        while (_savedWalls.Reader.TryRead(out SaveOrderBookWallsCommand? command))
        {
            saved.Add(command.Walls);
        }

        return saved;
    }

    private async Task PassUntilAsync(DateTimeOffset time)
    {
        while (_time.GetUtcNow() < time)
        {
            await PassSecondsAsync();
        }
    }

    // A calm book of BTCUSDT: 150 buy orders from 99.95 down and 150 sell orders from 100.05 up, 10 each, about 300 000 in all, so no
    // level is worth the threshold of about 3000; with a wall, the buy orders of 99.50 hold 100.
    private void Calm(Subscription subscription, bool wall = false)
    {
        subscription.Updated(
            new BybitOrderBookUpdate(
                "BTCUSDT",
                IsSnapshot: true,
                _time.GetUtcNow(),
                [.. Enumerable.Range(start: 0, count: 150).Select(level => new OrderBookLevel(99.95m - level * 0.01m, wall && level == 45 ? 100m : 10m))],
                [.. Enumerable.Range(start: 0, count: 150).Select(level => new OrderBookLevel(100.05m + level * 0.01m, size: 10m))]));
    }

    private void Bid(Subscription subscription, decimal price, decimal size)
    {
        Change(subscription, "BTCUSDT", [new OrderBookLevel(price, size)], []);
    }

    private void Trade(decimal price, decimal size, bool takerIsBuyer, BybitCategory category = BybitCategory.Linear)
    {
        _services!.GetRequiredService<IBybitTradeListener>().Traded(new BybitStreamTrade(category, "BTCUSDT", _time.GetUtcNow(), price, size, takerIsBuyer));
    }

    // The calm book from the start, its threshold there at 09:00:59, and the buy orders of 99.50 with 100 from 09:01:00 on: a wall from
    // 09:02:00, which goes to storage with the save of 09:06:04.
    private async Task<Subscription> WallAt9950Async()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Calm(subscription);
        await PassUntilAsync(Minute.AddSeconds(59));
        Bid(subscription, price: 99.50m, size: 100m);
        await PassUntilAsync(Minute.AddMinutes(2));

        return subscription;
    }

    private static StoredWall StoredAt9950(Instrument instrument)
    {
        return new StoredWall(
            WallGenerator.Generate(
                instrument.Id,
                Minute.AddDays(-1),
                OrderBookSide.Bid,
                price: 99.50m,
                placed: 150m,
                remaining: 100m,
                traded: 20m,
                fills: 3,
                threshold: 3000m),
            Start.AddMinutes(-2));
    }

    // The saves of minutes sent since the last time, the minutes of each.
    private List<IReadOnlyCollection<OrderBookMinute>> TakeSaved()
    {
        var saved = new List<IReadOnlyCollection<OrderBookMinute>>();

        while (_saved.Reader.TryRead(out SaveOrderBookMinutesCommand? command))
        {
            saved.Add(command.Minutes);
        }

        return saved;
    }

    // The times of the samples of the instrument so far.
    private List<DateTimeOffset> SampledAt(Instrument instrument)
    {
        return [.. _samples.Where(sample => sample.InstrumentId == instrument.Id).Select(sample => sample.Sample.Time)];
    }

    private static List<DateTimeOffset> Seconds(DateTimeOffset from, int count)
    {
        return [.. Enumerable.Range(start: 0, count).Select(second => from.AddSeconds(second))];
    }

    private void Snapshot(Subscription subscription, string symbol, decimal bid = 99.9m, decimal ask = 100.1m)
    {
        subscription.Updated(
            new BybitOrderBookUpdate(symbol, IsSnapshot: true, _time.GetUtcNow(), [new OrderBookLevel(bid, size: 10m)], [new OrderBookLevel(ask, size: 4m)]));
    }

    private void Change(Subscription subscription, string symbol, OrderBookLevel[] bids, OrderBookLevel[] asks)
    {
        subscription.Updated(new BybitOrderBookUpdate(symbol, IsSnapshot: false, _time.GetUtcNow(), bids, asks));
    }

    // The symbols resubscribed so far, once there is one: the resubscribing goes on apart from the passes.
    private static async Task<string[]> ResubscribedAsync(Subscription subscription)
    {
        DateTime until = DateTime.UtcNow + Patience;

        while (subscription.Resubscribed.IsEmpty && DateTime.UtcNow < until)
        {
            await Task.Delay(millisecondsDelay: 10);
        }

        return [.. subscription.Resubscribed];
    }

    private IReadOnlyList<FakeLogRecord> Logged(LogLevel level)
    {
        return [.. _services!.GetFakeLogCollector().GetSnapshot().Where(record => record.Level == level)];
    }

    private MetricCollector<T> Collect<T>(string name) where T : struct
    {
        return new MetricCollector<T>(_services!.GetRequiredService<IMeterFactory>(), OrderBookStreamMetrics.MeterName, name);
    }

    private static int? Books(MetricCollector<int> books)
    {
        books.RecordObservableInstruments();

        return books.LastMeasurement?.Value;
    }

    private static Instrument Delist(Instrument instrument)
    {
        instrument.Delist(Start.AddDays(-1));

        return instrument;
    }

    /// <summary>
    ///     The stream of Bybit for a test: it records every subscription with the listeners it was made with and takes it, unless the
    ///     test had it refuse the next one.
    /// </summary>
    private sealed class StreamStub : IBybitOrderBookStreamClient
    {
        private readonly Channel<Subscription> _subscriptions = Channel.CreateUnbounded<Subscription>();

        /// <summary>
        ///     Bybit refuses the next subscription.
        /// </summary>
        public bool RefusesNext { get; set; }

        public Task<IBybitOrderBookSubscription> SubscribeAsync(
            int depth,
            IReadOnlyCollection<string> symbols,
            Action<BybitOrderBookUpdate> updated,
            Action<IReadOnlyCollection<string>> lost,
            Action<IReadOnlyCollection<string>> restored,
            CancellationToken cancellationToken)
        {
            if (RefusesNext)
            {
                RefusesNext = false;

                return Task.FromException<IBybitOrderBookSubscription>(new TransientExchangeException("Bybit did not take the subscription."));
            }

            var subscription = new Subscription(depth, [.. symbols], updated, lost, restored);
            _subscriptions.Writer.TryWrite(subscription);

            return Task.FromResult<IBybitOrderBookSubscription>(subscription);
        }

        public async Task<Subscription> NextAsync()
        {
            return await _subscriptions.Reader.ReadAsync().AsTask().WaitAsync(Patience);
        }

        public bool HasNext()
        {
            return _subscriptions.Reader.TryPeek(out _);
        }
    }

    /// <summary>
    ///     A subscription the stub took: a resubscription of a symbol tells it lost, as the client does, and is recorded.
    /// </summary>
    private sealed class Subscription(
        int depth,
        string[] symbols,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored) : IBybitOrderBookSubscription
    {
        public int Depth { get; } = depth;

        public Action<BybitOrderBookUpdate> Updated { get; } = updated;

        public Action<IReadOnlyCollection<string>> Lost { get; } = lost;

        public Action<IReadOnlyCollection<string>> Restored { get; } = restored;

        public ConcurrentQueue<string> Resubscribed { get; } = new ConcurrentQueue<string>();

        public bool Ended { get; private set; }

        /// <summary>
        ///     Bybit refuses to subscribe anew: the symbol leaves the subscription, as the client leaves the symbols of its request.
        /// </summary>
        public bool RefusesResubscription { get; set; }

        /// <summary>
        ///     A resubscription waits for this until its token is cancelled, as one to a Bybit that does not answer.
        /// </summary>
        public TaskCompletionSource? Hangs { get; set; }

        public List<string> Subscribed { get; } = [.. symbols];

        public IReadOnlyCollection<string> Symbols => [.. Subscribed];

        public ValueTask DisposeAsync()
        {
            Ended = true;

            return ValueTask.CompletedTask;
        }

        public Task ResubscribeAsync(string symbol, CancellationToken cancellationToken)
        {
            Lost([symbol]);
            Resubscribed.Enqueue(symbol);

            if (Hangs is not null)
            {
                return Hangs.Task.WaitAsync(cancellationToken);
            }

            if (RefusesResubscription)
            {
                Subscribed.Remove(symbol);

                return Task.FromException(new TransientExchangeException("Bybit did not take the subscription."));
            }

            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task A_book_that_Bybit_does_not_subscribe_to_again_keeps_its_walls_and_goes_on_with_them_once_subscribed_anew()
    {
        Subscription subscription = await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();
        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);

        // Crossed at 09:06:05 and 09:06:06; Bybit does not take the new subscription.
        subscription.RefusesResubscription = true;
        Bid(subscription, price: 100.10m, size: 10m);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(9));
        Wall forgotten = TakeSavedWalls().SelectMany(walls => walls).Single();
        LiveOrderBook? whileForgotten = _services!.GetRequiredService<LiveOrderBooks>().Get(Btc.Id);

        // The next read of the catalog subscribes to it anew at 09:06:59.
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(59));
        Subscription anew = await _stream.NextAsync();
        Calm(anew, wall: true);
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(1));
        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(forgotten.Fills, Is.EqualTo(1));
            Assert.That(whileForgotten, Is.Null);
            Assert.That(anew.Symbols, Is.EqualTo(new[] { "BTCUSDT" }));
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(wall.End, Is.Null);
            Assert.That(wall.Fills, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task A_band_seen_in_a_part_of_a_minute_has_the_mean_of_the_samples_it_was_in()
    {
        BybitHas(Btc);
        await StartAsync(depth: 200);
        Subscription subscription = await _stream.NextAsync();

        // 200 buy orders down to 97.96 for 40 seconds, so the band of 5 % is wider than they reach; then a book visible whole, with buy
        // orders worth 1 000 000 in that band, for 20.
        subscription.Updated(
            new BybitOrderBookUpdate(
                "BTCUSDT",
                IsSnapshot: true,
                _time.GetUtcNow(),
                [.. Enumerable.Range(start: 0, count: 200).Select(level => new OrderBookLevel(99.95m - level * 0.01m, size: 1m))],
                [new OrderBookLevel(price: 100.05m, size: 1m)]));
        await PassSecondsAsync(count: 40);
        subscription.Updated(
            new BybitOrderBookUpdate(
                "BTCUSDT",
                IsSnapshot: true,
                _time.GetUtcNow(),
                [new OrderBookLevel(price: 99.95m, size: 2000m), new OrderBookLevel(price: 96m, size: 8334.375m)],
                [new OrderBookLevel(price: 100.05m, size: 1m)]));
        await PassSecondsAsync(count: 25);

        OrderBookMinute minute = TakeSaved().SelectMany(minutes => minutes).Single();
        Assert.Multiple(() =>
        {
            Assert.That(minute.Samples, Is.EqualTo(60));
            Assert.That(minute.BidDepths[4].Count, Is.EqualTo(20));
            Assert.That(minute.BidDepths[4].Value, Is.EqualTo(1_000_000).Within(1e-6));
            Assert.That(minute.BidReach.Count, Is.EqualTo(40));
        });
    }

    [Test]
    public async Task A_book_crossed_on_two_samples_in_a_row_is_logged_and_resubscribed_and_sampled_again_after_its_new_snapshot()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT", bid: 100.0m, ask: 100.1m);
        await PassSecondsAsync();

        Change(subscription, "BTCUSDT", [new OrderBookLevel(price: 100.2m, size: 3m)], []);
        await PassSecondsAsync(count: 3);
        string[] resubscribed = await ResubscribedAsync(subscription);
        Snapshot(subscription, "BTCUSDT", bid: 100.0m, ask: 100.1m);
        await PassSecondsAsync();

        Assert.Multiple(() =>
        {
            Assert.That(resubscribed, Is.EqualTo(new[] { "BTCUSDT" }));
            Assert.That(Logged(LogLevel.Warning).Select(record => record.Message), Has.Some.Contains("BTCUSDT"));
            Assert.That(SampledAt(Btc), Is.EqualTo(new[] { Minute, Minute.AddSeconds(4) }));
        });
    }

    [Test]
    public async Task A_book_is_sampled_at_every_whole_second_it_is_collected_sixty_times_a_minute()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");

        await PassSecondsAsync(count: 60);

        Assert.Multiple(() =>
        {
            Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 60)));
            Assert.That(_samples.Select(sample => sample.Sample.Mid), Is.All.EqualTo(100m));
        });
    }

    [Test]
    public async Task A_book_not_collected_for_twenty_seconds_gives_forty_samples_in_its_minute()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync(count: 10);

        subscription.Lost(["BTCUSDT"]);
        await PassSecondsAsync(count: 20);
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync(count: 30);

        Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 10).Concat(Seconds(Minute.AddSeconds(30), count: 30))));
    }

    [Test]
    public async Task A_book_with_no_sell_order_gives_no_sample()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        subscription.Updated(
            new BybitOrderBookUpdate("BTCUSDT", IsSnapshot: true, _time.GetUtcNow(), [new OrderBookLevel(price: 99.9m, size: 10m)], []));

        await PassSecondsAsync(count: 3);

        Assert.That(_samples, Is.Empty);
    }

    [Test]
    public async Task A_broken_connection_of_a_hundred_contracts_is_seen_in_the_metrics_as_books_that_drop_and_come_back_and_as_resyncs()
    {
        Instrument[] contracts =
        [
            .. Enumerable.Range(start: 1, count: 100).Select(number => InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear($"C{number}")))
        ];
        BybitHas(contracts);
        await StartAsync();
        using MetricCollector<int> books = Collect<int>("profitfox.bybit.orderbook.books");
        using MetricCollector<long> resyncs = Collect<long>("profitfox.bybit.orderbook.resyncs");
        using MetricCollector<long> messages = Collect<long>("profitfox.bybit.orderbook.messages");
        using MetricCollector<double> lag = Collect<double>("profitfox.bybit.orderbook.lag");
        Subscription subscription = await _stream.NextAsync();
        string[] symbols = [.. contracts.Select(contract => ((BybitListedInstrument)contract.Listing).Symbol)];

        foreach (string symbol in symbols)
        {
            Snapshot(subscription, symbol);
        }

        int? collected = Books(books);
        subscription.Lost(symbols);
        int? whileLost = Books(books);
        subscription.Restored(symbols);

        foreach (string symbol in symbols)
        {
            Snapshot(subscription, symbol);
        }

        Assert.Multiple(() =>
        {
            Assert.That(collected, Is.EqualTo(100));
            Assert.That(whileLost, Is.Zero);
            Assert.That(Books(books), Is.EqualTo(100));
            Assert.That(resyncs.GetMeasurementSnapshot().Sum(measurement => measurement.Value), Is.EqualTo(100));
            Assert.That(messages.GetMeasurementSnapshot().Sum(measurement => measurement.Value), Is.EqualTo(200));
            Assert.That(lag.GetMeasurementSnapshot(), Has.Count.EqualTo(200).And.All.Property("Value").EqualTo(0d));
        });
    }

    [Test]
    public async Task A_broken_connection_leaves_its_books_not_collected_each_until_its_own_snapshot()
    {
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        Snapshot(subscription, "ETHUSDT");
        await PassSecondsAsync(count: 35);

        // Lost at 09:00:34, after its pass; the snapshot of BTCUSDT comes at 09:00:49, before the pass of 09:00:50.
        subscription.Lost(["BTCUSDT", "ETHUSDT"]);
        await PassSecondsAsync(count: 15);
        subscription.Restored(["BTCUSDT", "ETHUSDT"]);
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync(count: 10);

        Assert.Multiple(() =>
        {
            Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 35).Concat(Seconds(Minute.AddSeconds(50), count: 10))));
            Assert.That(SampledAt(Eth), Is.EqualTo(Seconds(Minute, count: 35)));
        });
    }

    [Test]
    public async Task A_build_of_the_map_that_fails_is_tried_again_at_the_next_save()
    {
        _time = new WatchedTimeProvider(new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 23, minute: 44, second: 59, TimeSpan.Zero));
        var midnight = new DateTimeOffset(year: 2026, month: 12, day: 12, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        _sender.Send(Arg.Any<BuildOrderBookMapColumnsCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                call =>
                {
                    Saved(call);

                    return Task.FromException(new InvalidOperationException("Storage is down."));
                },
                Saved);
        BybitHas(Btc);
        await StartAsync();
        Snapshot(await _stream.NextAsync(), "BTCUSDT");

        await PassUntilAsync(midnight.AddSeconds(9));

        BuildOrderBookMapColumnsCommand[] builds = [.. _maps.OfType<BuildOrderBookMapColumnsCommand>()];
        Assert.That(
            builds,
            Is.EqualTo(
                new[]
                {
                    new BuildOrderBookMapColumnsCommand(MapInterval.FifteenMinutes, midnight.AddMinutes(-15)),
                    new BuildOrderBookMapColumnsCommand(MapInterval.FifteenMinutes, midnight.AddMinutes(-15)),
                    new BuildOrderBookMapColumnsCommand(MapInterval.OneHour, midnight.AddHours(-1)),
                    new BuildOrderBookMapColumnsCommand(MapInterval.FourHours, midnight.AddHours(-4)),
                    new BuildOrderBookMapColumnsCommand(MapInterval.OneDay, midnight.AddDays(-1))
                }));
    }

    [Test]
    public async Task A_change_of_the_depth_resubscribes_every_contract_at_the_next_read_of_the_catalog()
    {
        await StartAsync();
        Subscription first = await _stream.NextAsync();

        Change("OrderBookStream:Depth", "200");
        await PassSecondsAsync(count: 60);
        Subscription second = await _stream.NextAsync();

        Assert.Multiple(() =>
        {
            Assert.That(first.Ended, Is.True);
            Assert.That(second.Depth, Is.EqualTo(200));
            Assert.That(second.Symbols, Is.EquivalentTo(new[] { "BTCUSDT", "ETHUSDT" }));
        });
    }

    [Test]
    public async Task A_column_of_five_minutes_of_the_map_is_saved_after_its_period_with_the_mean_of_its_samples()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassUntilAsync(Minute.AddMinutes(5));
        bool beforeTheSave = _maps.IsEmpty;

        await PassUntilAsync(Minute.AddMinutes(5).AddSeconds(4));

        OrderBookMapColumn column = _maps.OfType<SaveOrderBookMapColumnsCommand>().Single().Columns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(beforeTheSave, Is.True);
            Assert.That(column.InstrumentId, Is.EqualTo(Btc.Id));
            Assert.That(column.Interval, Is.EqualTo(MapInterval.FiveMinutes));
            Assert.That(column.Time, Is.EqualTo(Minute));
            Assert.That(column.Samples, Is.EqualTo(300));
            Assert.That(column.ValueAt(OrderBookSide.Bid, OrderBookMapGrid.Row(99.9m)), Is.EqualTo(999).Within(1e-9));
            Assert.That(column.ValueAt(OrderBookSide.Ask, OrderBookMapGrid.Row(100.1m)), Is.EqualTo(400.4).Within(1e-9));
        });
    }

    [Test]
    public async Task A_collected_book_is_left_for_the_book_of_now_after_each_pass_and_taken_away_once_lost()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync();
        LiveOrderBooks books = _services!.GetRequiredService<LiveOrderBooks>();
        LiveOrderBook? collected = books.Get(Btc.Id);

        subscription.Lost(["BTCUSDT"]);
        await PassSecondsAsync();

        Assert.Multiple(() =>
        {
            Assert.That(collected?.Sample.Time, Is.EqualTo(Minute));
            Assert.That(collected?.Sample.Mid, Is.EqualTo(100m));
            Assert.That(collected?.WallThreshold, Is.Null);
            Assert.That(collected?.Walls, Is.Empty);
            Assert.That(books.Get(Btc.Id), Is.Null);
        });
    }

    [Test]
    public async Task A_collection_that_is_off_collects_no_book_and_counts_nothing()
    {
        await StartAsync(bybit: false);
        using MetricCollector<int> books = Collect<int>("profitfox.bybit.orderbook.books");
        using MetricCollector<long> resyncs = Collect<long>("profitfox.bybit.orderbook.resyncs");
        using MetricCollector<long> messages = Collect<long>("profitfox.bybit.orderbook.messages");

        await PassSecondsAsync(count: 61);

        Assert.Multiple(() =>
        {
            Assert.That(Books(books), Is.Zero);
            Assert.That(resyncs.GetMeasurementSnapshot(), Is.Empty);
            Assert.That(messages.GetMeasurementSnapshot(), Is.Empty);
        });
    }

    [Test]
    public async Task A_collection_that_is_off_subscribes_to_nothing_and_samples_nothing()
    {
        await StartAsync(bybit: false);

        await PassSecondsAsync(count: 61);

        Assert.Multiple(() =>
        {
            Assert.That(_stream.HasNext(), Is.False);
            Assert.That(_samples, Is.Empty);
        });
    }

    [Test]
    public async Task A_collection_turned_off_and_on_again_saves_what_it_had_and_goes_on_with_its_walls()
    {
        Subscription subscription = await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();
        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);

        // Off at the read of the catalog of 09:06:59, on again at the one of 09:07:59.
        Change("OrderBookStream:Bybit:Enabled", "False");
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(4));
        Wall whileOff = TakeSavedWalls().SelectMany(walls => walls).Single();
        OrderBookMapColumn[] columns = [.. _maps.OfType<SaveOrderBookMapColumnsCommand>().SelectMany(save => save.Columns)];
        Change("OrderBookStream:Bybit:Enabled", "True");
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(59));
        Subscription anew = await _stream.NextAsync();
        Calm(anew, wall: true);
        await PassUntilAsync(Minute.AddMinutes(8).AddSeconds(1));
        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(8).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(subscription.Ended, Is.True);
            Assert.That(whileOff.Fills, Is.EqualTo(1));
            Assert.That(columns.Select(column => column.Time), Does.Contain(Minute.AddMinutes(5)));
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(wall.Fills, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task A_collection_turned_off_ends_its_subscriptions_and_samples_nothing_from_the_next_read_of_the_catalog()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");

        Change("OrderBookStream:Bybit:Enabled", "False");
        await PassSecondsAsync(count: 60);
        bool ended = subscription.Ended;
        Change(subscription, "BTCUSDT", [new OrderBookLevel(price: 99.8m, size: 1m)], []);
        await PassSecondsAsync(count: 5);

        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.True);
            // The pass of 09:00:59 runs at the same moment as the read of the catalog, before or after it.
            Assert.That(SampledAt(Btc).Take(59), Is.EqualTo(Seconds(Minute, count: 59)));
            Assert.That(SampledAt(Btc), Has.All.LessThan(Minute.AddMinutes(1)));
        });
    }

    [Test]
    public async Task A_contract_Bybit_did_not_take_is_logged_and_subscribed_to_at_the_next_read_of_the_catalog()
    {
        BybitHas(Btc);
        _stream.RefusesNext = true;
        await StartAsync();

        bool subscribedBeforeTheRead = _stream.HasNext();
        await PassSecondsAsync(count: 60);
        Subscription subscription = await _stream.NextAsync();

        Assert.Multiple(() =>
        {
            Assert.That(Logged(LogLevel.Error), Is.Not.Empty);
            Assert.That(subscribedBeforeTheRead, Is.False);
            Assert.That(subscription.Symbols, Is.EqualTo(new[] { "BTCUSDT" }));
        });
    }

    [Test]
    public async Task A_contract_listed_since_is_the_only_one_subscribed_to_at_the_next_read_of_the_catalog()
    {
        BybitHas(Btc);
        await StartAsync();
        await _stream.NextAsync();

        BybitHas(Btc, Sol);
        await PassSecondsAsync(count: 60);
        Subscription subscription = await _stream.NextAsync();

        Assert.That(subscription.Symbols, Is.EqualTo(new[] { "SOLUSDT" }));
    }

    [Test]
    public void A_depth_Bybit_does_not_stream_stops_the_app()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OrderBookStream:Depth"] = "500" })
            .Build();
        using ServiceProvider services = Services(configuration);

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<OrderBookStreamSettings>>().Value);
    }

    [Test]
    public async Task A_level_that_stood_before_a_start_and_was_not_stored_makes_a_wall_with_a_new_start()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Calm(subscription, wall: true);

        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddSeconds(59)));
    }

    [Test]
    public async Task A_lost_wall_whose_saves_fail_goes_once_in_a_save_after_the_collection_was_turned_off_and_on()
    {
        _sender.Send(Arg.Any<SaveOrderBookWallsCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Saved(call);

                return _time.GetUtcNow() < Minute.AddMinutes(2) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Task.CompletedTask;
            });
        _stored = [StoredAt9950(Delisted)];
        BybitHas(Btc, Delisted);
        await StartAsync();

        // Off at the read of the catalog of 09:00:59, on again at the one of 09:01:59.
        Change("OrderBookStream:Bybit:Enabled", "False");
        await PassUntilAsync(Minute.AddSeconds(59));
        Change("OrderBookStream:Bybit:Enabled", "True");
        await PassUntilAsync(Minute.AddMinutes(2).AddSeconds(4));

        Assert.That(TakeSavedWalls()[^1], Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_contract_whose_pass_fails_leaves_the_other_contracts_sampled()
    {
        BybitHas(Btc, Eth);
        await StartAsync();
        DateTimeOffset? failedIn = null;
        _service!.Sampled += (_, sample) =>
        {
            // The first contract of each pass fails.
            if (failedIn != sample.Time)
            {
                failedIn = sample.Time;

                throw new InvalidOperationException("A listener failed.");
            }
        };
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        Snapshot(subscription, "ETHUSDT");

        await PassSecondsAsync(count: 3);

        Assert.Multiple(() =>
        {
            Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 3)));
            Assert.That(SampledAt(Eth), Is.EqualTo(Seconds(Minute, count: 3)));
        });
    }

    [Test]
    public async Task A_pass_that_fails_is_logged_and_the_passes_after_it_go_on()
    {
        BybitHas(Btc);
        await StartAsync();
        var failed = false;
        _service!.Sampled += (_, _) =>
        {
            if (!failed)
            {
                failed = true;

                throw new InvalidOperationException("A listener failed.");
            }
        };
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");

        await PassSecondsAsync(count: 3);

        Assert.Multiple(() =>
        {
            Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 3)));
            Assert.That(Logged(LogLevel.Error), Is.Not.Empty);
        });
    }

    [Test]
    public async Task A_minute_is_saved_after_its_end_with_its_samples_and_the_mean_of_each_value_over_them()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();

        // A spread of 0.001 for the first 30 seconds of 09:00 and of 0.003 for the last 30.
        Snapshot(subscription, "BTCUSDT", bid: 99.95m, ask: 100.05m);
        await PassSecondsAsync(count: 30);
        Snapshot(subscription, "BTCUSDT", bid: 99.85m, ask: 100.15m);
        await PassSecondsAsync(count: 30);
        List<IReadOnlyCollection<OrderBookMinute>> beforeTheEnd = TakeSaved();
        await PassSecondsAsync(count: 5);

        OrderBookMinute minute = TakeSaved().SelectMany(minutes => minutes).Single();
        Assert.Multiple(() =>
        {
            Assert.That(beforeTheEnd, Is.Empty);
            Assert.That(minute.InstrumentId, Is.EqualTo(Btc.Id));
            Assert.That(minute.Time, Is.EqualTo(Minute));
            Assert.That(minute.Samples, Is.EqualTo(60));
            Assert.That(minute.Spread.Value, Is.EqualTo(0.002).Within(1e-12));
            Assert.That(minute.BidDepths.Select(depth => depth.Count), Is.All.EqualTo(60));
        });
    }

    [Test]
    public async Task A_minute_the_book_was_not_collected_in_has_no_row()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync(count: 60);

        subscription.Lost(["BTCUSDT"]);
        await PassSecondsAsync(count: 65);

        Assert.That(TakeSaved().SelectMany(minutes => minutes).Select(minute => minute.Time), Is.EqualTo(new[] { Minute }));
    }

    [Test]
    public void A_pass_that_wakes_a_little_before_its_second_does_not_sample_that_second_again()
    {
        DateTimeOffset early = Minute.AddMilliseconds(-0.4);

        Assert.Multiple(() =>
        {
            Assert.That(OrderBookStreamBackgroundService.NextSecond(early, last: null), Is.EqualTo(Minute));
            Assert.That(OrderBookStreamBackgroundService.NextSecond(early, Minute), Is.EqualTo(Minute.AddSeconds(1)));
            Assert.That(OrderBookStreamBackgroundService.NextSecond(Minute.AddMilliseconds(3), Minute), Is.EqualTo(Minute.AddSeconds(1)));
            Assert.That(OrderBookStreamBackgroundService.NextSecond(Minute.AddSeconds(2.3), Minute), Is.EqualTo(Minute.AddSeconds(3)));
        });
    }

    [Test]
    public async Task A_resubscription_that_waits_on_Bybit_does_not_hold_the_passes_over_the_other_books()
    {
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT", bid: 100.0m, ask: 100.1m);
        Snapshot(subscription, "ETHUSDT");
        subscription.Hangs = new TaskCompletionSource();

        Change(subscription, "BTCUSDT", [new OrderBookLevel(price: 100.2m, size: 3m)], []);
        await PassSecondsAsync(count: 5);
        string[] resubscribed = await ResubscribedAsync(subscription);

        Assert.Multiple(() =>
        {
            Assert.That(resubscribed, Is.EqualTo(new[] { "BTCUSDT" }));
            Assert.That(SampledAt(Eth), Is.EqualTo(Seconds(Minute, count: 5)));
        });
    }

    [Test]
    public async Task A_save_of_the_map_that_fails_is_sent_again_and_the_builds_wait_for_it()
    {
        _time = new WatchedTimeProvider(new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 23, minute: 44, second: 59, TimeSpan.Zero));
        var midnight = new DateTimeOffset(year: 2026, month: 12, day: 12, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        _sender.Send(Arg.Any<SaveOrderBookMapColumnsCommand>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Saved(call);

                return _time.GetUtcNow() == midnight.AddSeconds(4) ? Task.FromException(new InvalidOperationException("Storage is down.")) : Task.CompletedTask;
            });
        BybitHas(Btc);
        await StartAsync();
        Snapshot(await _stream.NextAsync(), "BTCUSDT");
        await PassUntilAsync(midnight.AddSeconds(-1));
        int before = _maps.Count;

        await PassUntilAsync(midnight.AddSeconds(9));

        object[] after = [.. _maps.Skip(before)];
        Assert.Multiple(() =>
        {
            Assert.That(after[0], Is.InstanceOf<SaveOrderBookMapColumnsCommand>());
            Assert.That(after[1], Is.InstanceOf<SaveOrderBookMapColumnsCommand>());
            Assert.That(((SaveOrderBookMapColumnsCommand)after[1]).Columns, Is.EqualTo(((SaveOrderBookMapColumnsCommand)after[0]).Columns));
            Assert.That(after.Skip(2).ToArray(), Has.Length.EqualTo(4).And.All.InstanceOf<BuildOrderBookMapColumnsCommand>());
        });
    }

    [Test]
    public async Task A_quiet_book_stays_collected_and_is_sampled_every_second()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");

        await PassSecondsAsync(count: 180);

        Assert.That(SampledAt(Btc), Is.EqualTo(Seconds(Minute, count: 180)));
    }

    [Test]
    public async Task A_save_of_minutes_that_fails_sends_the_same_minutes_at_the_next_save()
    {
        _sender.Send(Arg.Any<SaveOrderBookMinutesCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                call =>
                {
                    Saved(call);

                    return Task.FromException(new InvalidOperationException("Storage is down."));
                },
                Saved);
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassSecondsAsync(count: 65);
        List<IReadOnlyCollection<OrderBookMinute>> failed = TakeSaved();

        await PassSecondsAsync(count: 5);

        List<IReadOnlyCollection<OrderBookMinute>> again = TakeSaved();
        Assert.Multiple(() =>
        {
            Assert.That(failed, Has.Count.EqualTo(1));
            Assert.That(again, Has.Count.EqualTo(1));
            Assert.That(again[0], Is.EqualTo(failed[0]));
        });
    }

    [Test]
    public async Task A_save_of_walls_that_fails_is_sent_again_with_the_walls_as_they_are_now()
    {
        _sender.Send(Arg.Any<SaveOrderBookWallsCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                call =>
                {
                    Saved(call);

                    return Task.FromException(new InvalidOperationException("Storage is down."));
                },
                Saved);
        await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        List<IReadOnlyCollection<Wall>> failed = TakeSavedWalls();

        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(9));

        Assert.Multiple(() =>
        {
            Assert.That(failed.SelectMany(walls => walls).Single().Fills, Is.Zero);
            Assert.That(TakeSavedWalls().SelectMany(walls => walls).Single().Fills, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_trade_at_the_price_of_a_wall_against_it_counts_for_it_and_any_other_does_not()
    {
        await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();

        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        Trade(price: 99.40m, size: 5m, takerIsBuyer: false);
        Trade(price: 99.50m, size: 5m, takerIsBuyer: true);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(9));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.Fills, Is.EqualTo(1));
            Assert.That(wall.Traded, Is.EqualTo(5m));
        });
    }

    [Test]
    public async Task A_trade_of_spot_at_the_price_of_a_wall_does_not_count_for_it()
    {
        await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();

        Trade(price: 99.50m, size: 5m, takerIsBuyer: false, BybitCategory.Spot);
        Trade(price: 99.50m, size: 2m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(9));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.Fills, Is.EqualTo(1));
            Assert.That(wall.Traded, Is.EqualTo(2m));
        });
    }

    [Test]
    public async Task A_wall_of_a_contract_that_left_the_catalog_while_it_was_not_subscribed_to_ends_lost_when_it_was_left()
    {
        await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();

        // Off at the read of the catalog of 09:06:59; delisted when it is on again, at the one of 09:07:59.
        Change("OrderBookStream:Bybit:Enabled", "False");
        await PassUntilAsync(Minute.AddMinutes(7));
        BybitHas(Delist(InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear(), id: Btc.Id)));
        Change("OrderBookStream:Bybit:Enabled", "True");
        await PassUntilAsync(Minute.AddMinutes(8).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(Minute.AddMinutes(6).AddSeconds(59)));
        });
    }

    [Test]
    public async Task A_wall_stays_while_its_book_is_not_collected_and_goes_on_after_the_rebuild_when_its_level_is_there()
    {
        Subscription subscription = await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(3));

        subscription.Lost(["BTCUSDT"]);
        await PassUntilAsync(Minute.AddMinutes(3).AddSeconds(30));
        Calm(subscription, wall: true);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(wall.End, Is.Null);
            Assert.That(wall.Placed, Is.EqualTo(100m));
            Assert.That(wall.Remaining, Is.EqualTo(100m));
        });
    }

    [Test]
    public async Task A_wall_stored_open_of_a_contract_no_longer_subscribed_to_ends_lost_when_it_was_saved_last()
    {
        _stored = [StoredAt9950(Delisted)];
        BybitHas(Btc, Delisted);
        await StartAsync();

        await PassUntilAsync(Minute.AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.InstrumentId, Is.EqualTo(Delisted.Id));
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(Start.AddMinutes(-2)));
        });
    }

    [Test]
    public async Task A_wall_stored_open_whose_level_is_gone_after_a_start_ends_lost_when_it_was_saved_last()
    {
        _stored = [StoredAt9950(Btc)];
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Calm(subscription);

        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddDays(-1)));
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(Start.AddMinutes(-2)));
        });
    }

    [Test]
    public async Task A_wall_stored_open_whose_level_is_there_after_a_start_goes_on_with_its_start_and_sums()
    {
        _stored = [StoredAt9950(Btc)];
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Calm(subscription, wall: true);
        await PassUntilAsync(Minute.AddSeconds(59));

        Trade(price: 99.50m, size: 1m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(1).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddDays(-1)));
            Assert.That(wall.End, Is.Null);
            Assert.That(wall.Placed, Is.EqualTo(150m));
            Assert.That(wall.Remaining, Is.EqualTo(100m));
            Assert.That(wall.Fills, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task A_wall_that_changed_between_two_saves_is_saved_once_with_what_it_is_now()
    {
        await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));
        TakeSavedWalls();

        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        Trade(price: 99.50m, size: 5m, takerIsBuyer: false);
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(9));
        List<IReadOnlyCollection<Wall>> changed = TakeSavedWalls();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(14));

        Assert.Multiple(() =>
        {
            Assert.That(changed.SelectMany(walls => walls).Single().Fills, Is.EqualTo(2));
            Assert.That(TakeSavedWalls(), Is.Empty);
        });
    }

    [Test]
    public async Task A_wall_that_stood_five_minutes_is_saved_with_its_start_and_one_that_ended_sooner_is_not()
    {
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Calm(subscription);
        await PassUntilAsync(Minute.AddSeconds(59));
        Bid(subscription, price: 99.50m, size: 100m);
        Bid(subscription, price: 99.40m, size: 100m);
        await PassUntilAsync(Minute.AddMinutes(2));

        Bid(subscription, price: 99.40m, size: 10m);
        await PassUntilAsync(Minute.AddMinutes(6));
        List<IReadOnlyCollection<Wall>> beforeFiveMinutes = TakeSavedWalls();
        await PassUntilAsync(Minute.AddMinutes(6).AddSeconds(4));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(beforeFiveMinutes, Is.Empty);
            Assert.That(wall.InstrumentId, Is.EqualTo(Btc.Id));
            Assert.That(wall.Side, Is.EqualTo(OrderBookSide.Bid));
            Assert.That(wall.Price, Is.EqualTo(99.50m));
            Assert.That(wall.StartedAt, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(wall.EndedAt, Is.Null);
        });
    }

    [Test]
    public async Task A_wall_whose_level_is_gone_after_the_rebuild_ends_lost_at_the_first_sample()
    {
        Subscription subscription = await WallAt9950Async();
        await PassUntilAsync(Minute.AddMinutes(7));
        TakeSavedWalls();

        subscription.Lost(["BTCUSDT"]);
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(30));
        Calm(subscription);
        await PassUntilAsync(Minute.AddMinutes(7).AddSeconds(34));

        Wall wall = TakeSavedWalls().SelectMany(walls => walls).Single();
        Assert.Multiple(() =>
        {
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(Minute.AddMinutes(7).AddSeconds(31)));
        });
    }

    [Test]
    public async Task Only_the_perpetual_contracts_quoted_in_USDT_that_are_listed_are_subscribed_to_at_the_depth_of_the_settings()
    {
        BybitHas(Btc, BtcSpot, BtcPerp, BtcFutures, Delisted);
        await StartAsync();

        Subscription subscription = await _stream.NextAsync();

        Assert.Multiple(() =>
        {
            Assert.That(subscription.Depth, Is.EqualTo(1000));
            Assert.That(subscription.Symbols, Is.EqualTo(new[] { "BTCUSDT" }));
            Assert.That(_stream.HasNext(), Is.False);
        });
    }

    [Test]
    public async Task The_book_of_now_has_no_walls_while_the_restored_ones_wait_for_a_threshold()
    {
        _stored = [StoredAt9950(Btc)];
        BybitHas(Btc);
        await StartAsync();
        Calm(await _stream.NextAsync(), wall: true);

        await PassSecondsAsync(count: 5);

        LiveOrderBook? book = _services!.GetRequiredService<LiveOrderBooks>().Get(Btc.Id);
        Assert.Multiple(() =>
        {
            Assert.That(book?.WallThreshold, Is.Null);
            Assert.That(book?.Walls, Is.Empty);
        });
    }

    [Test]
    public async Task The_longer_columns_of_the_map_are_built_after_the_columns_of_five_minutes_at_the_ends_of_their_periods_and_not_before()
    {
        _time = new WatchedTimeProvider(new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 23, minute: 44, second: 59, TimeSpan.Zero));
        var midnight = new DateTimeOffset(year: 2026, month: 12, day: 12, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        BybitHas(Btc);
        await StartAsync();
        Subscription subscription = await _stream.NextAsync();
        Snapshot(subscription, "BTCUSDT");
        await PassUntilAsync(midnight.AddSeconds(-1));
        object[] beforeMidnight = [.. _maps];

        await PassUntilAsync(midnight.AddSeconds(4));

        object[] atMidnight = [.. _maps.Skip(beforeMidnight.Length)];
        Assert.Multiple(() =>
        {
            Assert.That(beforeMidnight.OfType<BuildOrderBookMapColumnsCommand>(), Is.Empty);
            Assert.That(atMidnight[0], Is.InstanceOf<SaveOrderBookMapColumnsCommand>());
            Assert.That(
                atMidnight.OfType<BuildOrderBookMapColumnsCommand>(),
                Is.EquivalentTo(
                    new[]
                    {
                        new BuildOrderBookMapColumnsCommand(MapInterval.FifteenMinutes, midnight.AddMinutes(-15)),
                        new BuildOrderBookMapColumnsCommand(MapInterval.OneHour, midnight.AddHours(-1)),
                        new BuildOrderBookMapColumnsCommand(MapInterval.FourHours, midnight.AddHours(-4)),
                        new BuildOrderBookMapColumnsCommand(MapInterval.OneDay, midnight.AddDays(-1))
                    }));
        });
    }
}