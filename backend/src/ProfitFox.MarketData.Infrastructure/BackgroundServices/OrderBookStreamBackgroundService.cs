using System.Collections.Concurrent;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMapColumns;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMinutes;
using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookWalls;
using ProfitFox.MarketData.Application.Contracts.Instruments;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the order books of the perpetual contracts of Bybit quoted in USDT while <see cref="OrderBookStreamSettings" /> enable
///     Bybit: it subscribes to the books of the listed ones at <see cref="OrderBookStreamSettings.Depth" /> levels a side, keeps each in
///     memory from its snapshot and the changes after it, and samples every collected book once a second, at a whole second of UTC, so
///     a pass sees all of them at one moment. It reads the catalog again every <see cref="OrderBookStreamSettings.RefreshSeconds" /> for
///     the contracts listed since and the ones Bybit did not take, and the settings with it: turned off, the collection ends its
///     subscriptions; with another depth, it subscribes to every contract anew. A book crossed on two samples in a row is subscribed to
///     again for a new snapshot, apart from the passes, so a Bybit slow to answer holds none of them. A delisted contract stays
///     subscribed until the app restarts.
///     The samples of each minute make a minute of the book, the mean of each value over them, which ends with its minute or with the
///     subscription. The samples and the trades the stream of candles hears find the walls of each book (<see cref="OrderBookWalls" />),
///     under the rules of the settings a contract was first subscribed to with. Every <see cref="OrderBookStreamSettings.SaveSeconds" />
///     the minutes that ended and the walls that changed are saved; a save that fails is sent again at the next one, with the walls as
///     they are then. Once after the start, before it subscribes, the collection reads the walls storage holds open: the ones of a
///     contract it subscribes to are checked against its first sample, each by the threshold it started with, the ones of any other
///     contract end as lost when they were saved the last time. A contract whose subscription ended, as the collection was turned off or
///     Bybit did not take it again, keeps its walls: they are saved as they change and go on once it is subscribed to anew; its minute and
///     its column end then. If it left the catalog meanwhile, its walls end as lost when its subscription ended, at the next read of the
///     catalog with Bybit on. A stop of
///     the app loses the samples of the minute that goes on and the walls that did not stand long enough to be stored. After each pass the
///     last sample of every collected book, its threshold and, once there is one, its walls are left for the book of now
///     (<see cref="LiveOrderBooks" />).
///     The samples of each five minutes make a column of the map of the book (<see cref="OrderBookMapAccumulator" />), saved with the
///     minutes; when a period of 15 minutes, an hour, four hours or a day ends, its columns are built from the stored columns of five
///     minutes once those are saved. A stop of the app loses the samples of the five minutes that go on, and a period that ends while
///     the app is stopped is not built. A failure of a pass or of a save is logged, and the next one goes on.
/// </summary>
internal sealed class OrderBookStreamBackgroundService(
    IServiceScopeFactory scopes,
    IBybitOrderBookStreamClient bybit,
    TradeRelay trades,
    LiveOrderBooks books,
    IOptionsMonitor<OrderBookStreamSettings> settings,
    OrderBookStreamMetrics metrics,
    TimeProvider time,
    ILogger<OrderBookStreamBackgroundService> logger) : BackgroundService
{
    private const string Usdt = "USDT";

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // The longer columns of the map, built from the columns of five minutes when their period ends.
    private static readonly MapInterval[] LongerColumns = [MapInterval.FifteenMinutes, MapInterval.OneHour, MapInterval.FourHours, MapInterval.OneDay];

    // The contracts subscribed to, by symbol. The pass, the saving and the trades read them while a read of the catalog adds to them.
    private readonly ConcurrentDictionary<string, OrderBookContract> _contracts = new ConcurrentDictionary<string, OrderBookContract>();

    // The contracts whose subscription ended, by instrument, with the walls they keep until they are subscribed to anew.
    private readonly ConcurrentDictionary<Guid, OrderBookContract> _detached = new ConcurrentDictionary<Guid, OrderBookContract>();

    // The subscriptions, which the read of the catalog and the resubscribing of crossed books change one at a time.
    private readonly List<IBybitOrderBookSubscription> _subscriptions = [];

    private readonly SemaphoreSlim _subscribing = new SemaphoreSlim(initialCount: 1, maxCount: 1);

    // The contracts whose books a pass found crossed, to subscribe to again apart from the passes.
    private readonly Channel<OrderBookContract> _crossed = Channel.CreateUnbounded<OrderBookContract>();

    // The minutes that ended since the last save; the pass adds to them, the saving takes them.
    private readonly ConcurrentQueue<OrderBookMinute> _endedMinutes = new ConcurrentQueue<OrderBookMinute>();

    // The ended minutes not stored yet, by contract and time, which only the saving reads: a save that failed sends them again.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Time), OrderBookMinute> _unsavedMinutes = [];

    // The columns of five minutes of the map that ended since the last save, and the longer columns to build once those are stored; the
    // pass adds to them, the saving takes them.
    private readonly ConcurrentQueue<OrderBookMapColumn> _endedColumns = new ConcurrentQueue<OrderBookMapColumn>();

    private readonly ConcurrentQueue<BuildOrderBookMapColumnsCommand> _builds = new ConcurrentQueue<BuildOrderBookMapColumnsCommand>();

    // The ended columns not stored yet, by contract and time, and the builds not done yet, which only the saving reads.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Time), OrderBookMapColumn> _unsavedColumns = [];

    private readonly List<BuildOrderBookMapColumnsCommand> _unbuilt = [];

    // The walls storage held open whose contract nothing collects; the read of the catalog adds to them, the saving takes them.
    private readonly ConcurrentQueue<Wall> _lostWalls = new ConcurrentQueue<Wall>();

    // Those of them not stored yet, by the key of a stored wall, which only the saving reads.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset StartedAt, OrderBookSide Side, decimal Price), Wall> _unsavedLostWalls = [];

    // The walls storage holds open, by contract, until the contract is subscribed to; read once, before the first subscription.
    private Dictionary<Guid, List<StoredWall>>? _storedWalls;

    // The depth of the subscriptions there are.
    private int _depth;

    // The five minutes of the map the last pass was in; none before the first pass.
    private DateTimeOffset? _mapPeriod;

    /// <summary>
    ///     Every sample of a collected book, with the id of its contract, on the thread of the pass.
    /// </summary>
    internal event Action<Guid, OrderBookSample>? Sampled;

    public override void Dispose()
    {
        _subscribing.Dispose();
        base.Dispose();
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        metrics.CountBooks(() => _contracts.Values.Count(contract => contract.Book.IsCollected));
        trades.ListenToLinear(Traded);

        return Task.WhenAll(SubscribeAsync(stoppingToken), SampleAsync(stoppingToken), ResubscribeCrossedAsync(stoppingToken), SaveAsync(stoppingToken));
    }

    /// <summary>
    ///     The whole second of UTC to sample at after <paramref name="now" />, and after <paramref name="last" />, the second sampled last:
    ///     a timer may wake a little before its moment, and the second it woke for is not sampled twice. A pass that took longer than a
    ///     second leaves out the seconds it took.
    /// </summary>
    internal static DateTimeOffset NextSecond(DateTimeOffset now, DateTimeOffset? last)
    {
        DateTimeOffset next = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero).Add(Second);

        return last is { } sampled && next <= sampled ? sampled.Add(Second) : next;
    }

    // Subscribes to what the catalog lists and is not subscribed to yet, again and again; the subscriptions end with the service.
    private async Task SubscribeAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        OrderBookStreamSettings stream = settings.CurrentValue;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _subscribing.WaitAsync(stoppingToken);

                try
                {
                    if (!stream.Bybit.Enabled || stream.Depth != _depth)
                    {
                        await UnsubscribeAsync();
                    }

                    if (stream.Bybit.Enabled)
                    {
                        await SubscribeToBybitAsync(stream, stoppingToken);
                    }
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "A read of the catalog for the order books failed; it is tried again later.");
                }
                finally
                {
                    _subscribing.Release();
                }

                await Task.Delay(TimeSpan.FromSeconds(stream.RefreshSeconds), time, stoppingToken);

                stream = settings.CurrentOrLastValid(stream, logger);
            }
        }
        finally
        {
            await UnsubscribeAsync();
        }
    }

    // One subscription for the listed perpetual contracts quoted in USDT not subscribed to yet: all of them at the first read, later
    // only the ones listed since, the ones Bybit did not take and the ones whose subscription ended. Nothing is subscribed to until the
    // walls storage holds open are read, nor while the catalog cannot be read.
    private async Task SubscribeToBybitAsync(OrderBookStreamSettings stream, CancellationToken stoppingToken)
    {
        if (await StoredWallsAsync(stoppingToken) is not { } stored)
        {
            return;
        }

        IReadOnlyCollection<InstrumentInternal> instruments = await scopes.InstrumentsOrNoneAsync(Exchange.Bybit, logger, stoppingToken);

        if (instruments.Count == 0)
        {
            return;
        }

        (Guid Id, string Symbol)[] perpetuals =
        [
            .. instruments
                .Where(instrument => instrument.DelistedAt is null)
                .Select(instrument => (instrument.Id, Listing: (BybitListedInstrumentInternal)instrument.Listing))
                .Where(contract => IsUsdtPerpetual(contract.Listing))
                .Select(contract => (contract.Id, contract.Listing.Symbol))
        ];
        EndWallsOfNoContract(stored, [.. perpetuals.Select(contract => contract.Id)]);
        LoseWallsOfDelisted([.. perpetuals.Select(contract => contract.Id)]);

        var rules = new WallRules(
            stream.WallShare,
            TimeSpan.FromSeconds(stream.WallMinSeconds),
            TimeSpan.FromSeconds(stream.WallKeepSeconds),
            stream.MaxWallsPerSide);
        var listed = perpetuals
            .Where(contract => !_contracts.ContainsKey(contract.Symbol))
            .ToDictionary(contract => contract.Symbol, contract => Contract(contract.Id, contract.Symbol, stream.Depth, rules, stored));

        if (listed.Count == 0)
        {
            return;
        }

        try
        {
            _subscriptions.Add(
                await bybit.SubscribeAsync(
                    stream.Depth,
                    listed.Keys,
                    update => Update(listed, update),
                    symbols => Lost(listed, symbols),
                    _ =>
                    {
                        // A book is whole again with its snapshot, not with its connection.
                    },
                    stoppingToken));
            _depth = stream.Depth;

            foreach (OrderBookContract contract in listed.Values)
            {
                lock (contract.Lock)
                {
                    contract.Detached = false;
                }

                _contracts[contract.Symbol] = contract;
                _detached.TryRemove(contract.InstrumentId, out _);
                stored.Remove(contract.InstrumentId);
            }

            logger.LogInformation(
                "Subscribed to the order books of {Count} perpetual contracts of Bybit, {Depth} levels a side.",
                listed.Count,
                stream.Depth);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Subscribing to the order books of {Count} contracts of Bybit failed; it is tried again later.", listed.Count);
        }
    }

    private static bool IsUsdtPerpetual(BybitListedInstrumentInternal listing)
    {
        return listing is { Category: BybitCategory.Linear, ContractType: BybitContractType.LinearPerpetual, QuoteAsset: Usdt };
    }

    // The walls storage holds open, read once before the first subscription; null when they cannot be read, which is logged. The walls of
    // a contract whose subscription ended stay in memory, so they are not read again.
    private async Task<Dictionary<Guid, List<StoredWall>>?> StoredWallsAsync(CancellationToken stoppingToken)
    {
        if (_storedWalls is not null)
        {
            return _storedWalls;
        }

        try
        {
            IReadOnlyList<StoredWall> stored = await scopes.SendAsync(new GetOpenOrderBookWallsQuery(), stoppingToken);
            _storedWalls = stored.GroupBy(wall => wall.Wall.InstrumentId).ToDictionary(walls => walls.Key, walls => walls.ToList());
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Reading the open walls of the order books failed; nothing is subscribed to until they are read.");
        }

        return _storedWalls;
    }

    // The walls storage holds open of a contract the collection does not subscribe to end as lost when they were saved the last time.
    private void EndWallsOfNoContract(Dictionary<Guid, List<StoredWall>> stored, HashSet<Guid> perpetuals)
    {
        foreach (Guid instrumentId in stored.Keys.Where(instrumentId => !perpetuals.Contains(instrumentId)).ToArray())
        {
            foreach (StoredWall wall in stored[instrumentId])
            {
                _lostWalls.Enqueue(wall.Wall.Close(WallEnd.Lost, wall.SavedAt));
            }

            stored.Remove(instrumentId);
        }
    }

    // The walls of a contract whose subscription ended and which left the catalog since end as lost when its subscription ended: it is
    // not subscribed to again. They are saved with the walls of the contracts collected.
    private void LoseWallsOfDelisted(HashSet<Guid> perpetuals)
    {
        foreach (OrderBookContract contract in _detached.Values.Where(contract => !perpetuals.Contains(contract.InstrumentId)))
        {
            lock (contract.Lock)
            {
                contract.Walls.Lose(contract.DetachedAt);
            }
        }
    }

    // A contract whose subscription ended goes on with its walls and a new book; any other starts with the walls storage held open.
    private OrderBookContract Contract(Guid instrumentId, string symbol, int depth, WallRules rules, Dictionary<Guid, List<StoredWall>> stored)
    {
        if (_detached.TryGetValue(instrumentId, out OrderBookContract? detached))
        {
            lock (detached.Lock)
            {
                detached.Book = OrderBook.Create(depth);
                detached.Resubscribing = false;
            }

            return detached;
        }

        var walls = OrderBookWalls.Create(instrumentId, rules);

        if (stored.TryGetValue(instrumentId, out List<StoredWall>? open))
        {
            walls.Restore(open);
        }

        return new OrderBookContract(instrumentId, symbol, OrderBook.Create(depth), walls);
    }

    // Ends the subscriptions; the contracts keep their walls, and are subscribed to anew when Bybit is on again.
    private async Task UnsubscribeAsync()
    {
        foreach (IBybitOrderBookSubscription subscription in _subscriptions)
        {
            await subscription.DisposeAsync();
        }

        _subscriptions.Clear();

        foreach (string symbol in _contracts.Keys)
        {
            Detach(symbol);
        }
    }

    // The contract is subscribed to no more: its book is not collected, its minute and its column end, the book of now has it no more,
    // and its walls wait for a new subscription.
    private void Detach(string symbol)
    {
        if (!_contracts.TryRemove(symbol, out OrderBookContract? contract))
        {
            return;
        }

        lock (contract.Lock)
        {
            contract.Detached = true;
            contract.DetachedAt = time.GetUtcNow();
            contract.Book.Lose();
            EndMinute(contract);
            EndMap(contract);
            books.Remove(contract.InstrumentId);
        }

        _detached[contract.InstrumentId] = contract;
    }

    // Called on the threads of the stream. A snapshot of a book that is not collected rebuilds it, and its walls are checked against
    // its next sample.
    private void Update(Dictionary<string, OrderBookContract> contracts, BybitOrderBookUpdate update)
    {
        if (!contracts.TryGetValue(update.Symbol, out OrderBookContract? contract))
        {
            return;
        }

        metrics.Received(time.GetUtcNow() - update.Time);

        lock (contract.Lock)
        {
            if (update.IsSnapshot)
            {
                if (!contract.Book.IsCollected)
                {
                    contract.Walls.Rebuilt();
                }

                contract.Book.Snapshot(update.Bids, update.Asks);
                contract.Resubscribing = false;
            }
            else
            {
                contract.Book.Update(update.Bids, update.Asks);
            }
        }
    }

    private void Lost(Dictionary<string, OrderBookContract> contracts, IReadOnlyCollection<string> symbols)
    {
        var resyncs = 0;

        foreach (string symbol in symbols)
        {
            OrderBookContract contract = contracts[symbol];

            lock (contract.Lock)
            {
                if (contract.Book.IsCollected)
                {
                    resyncs++;
                }

                contract.Book.Lose();
            }
        }

        metrics.Resynced(resyncs);
    }

    // Called on the threads of the stream of candles for every trade of a linear contract: only one at the price of a wall counts.
    private void Traded(BybitStreamTrade trade)
    {
        if (!_contracts.TryGetValue(trade.Symbol, out OrderBookContract? contract))
        {
            return;
        }

        lock (contract.Lock)
        {
            contract.Walls.Trade(trade.Price, trade.Size, trade.TakerIsBuyer, trade.Time);
        }
    }

    // A pass over the books at every whole second. A contract whose pass fails is logged, and the other contracts and the next pass go
    // on.
    private async Task SampleAsync(CancellationToken stoppingToken)
    {
        DateTimeOffset? last = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset second = NextSecond(time.GetUtcNow(), last);
            await time.DelayUntilAsync(second, stoppingToken);

            Pass(second);
            last = second;
        }
    }

    private void Pass(DateTimeOffset second)
    {
        DateTimeOffset period = MapInterval.FiveMinutes.StartOf(second);

        foreach (OrderBookContract contract in _contracts.Values)
        {
            try
            {
                Pass(contract, second, period);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The pass over the order book of {Symbol} of {Second:O} failed.", contract.Symbol, second);
            }
        }

        BuildEnded(period);
    }

    // The pass over one book: its sample, its minute, its walls, its column and its book of now.
    private void Pass(OrderBookContract contract, DateTimeOffset second, DateTimeOffset period)
    {
        OrderBookSample? sample;
        IReadOnlyList<Wall> refused = [];

        lock (contract.Lock)
        {
            if (contract.Detached)
            {
                return;
            }

            sample = contract.Book.Sample(second);

            if (contract.Minute?.Time != MinuteRange.StartOfMinute(second))
            {
                EndMinute(contract);
            }

            if (contract.Map?.Time != period)
            {
                EndMap(contract);
            }

            if (sample is not null)
            {
                contract.Minute = (contract.Minute ?? OrderBookMinute.Start(contract.InstrumentId, MinuteRange.StartOfMinute(second))).Add(sample);
                refused = contract.Walls.Observe(contract.Book, sample);
                (contract.Map ??= OrderBookMapAccumulator.Start(contract.InstrumentId, period)).Add(contract.Book, sample);

                // Under the lock, so a contract whose subscription ended meanwhile is never put back. A book with no threshold shows no
                // walls, even the restored ones that go on.
                decimal? threshold = contract.Walls.Threshold;
                books.Publish(contract.InstrumentId, new LiveOrderBook(sample, threshold, threshold is null ? [] : contract.Walls.Open));
            }
            else
            {
                books.Remove(contract.InstrumentId);
            }

            if (contract.Book.IsCrossed && !contract.Resubscribing)
            {
                contract.Resubscribing = true;
                _crossed.Writer.TryWrite(contract);
                metrics.Resynced(books: 1);
            }
        }

        foreach (Wall wall in refused)
        {
            logger.LogWarning(
                "The {Side} of {Symbol} at {Price} stood as a wall, but its side holds {Max} walls already; it is no wall.",
                wall.Side,
                contract.Symbol,
                wall.Price,
                contract.Walls.Rules.MaxPerSide);
        }

        if (sample is not null)
        {
            Sampled?.Invoke(contract.InstrumentId, sample);
        }
    }

    // The longer columns whose period ended with the five minutes before this one are built once the columns of five minutes this pass
    // ended are stored. Nothing is built while nothing is collected.
    private void BuildEnded(DateTimeOffset period)
    {
        if (_mapPeriod is not null && _mapPeriod != period && !_contracts.IsEmpty)
        {
            foreach (MapInterval interval in LongerColumns.Where(interval => interval.StartOf(period) == period))
            {
                _builds.Enqueue(new BuildOrderBookMapColumnsCommand(interval, period - interval.Length()));
            }
        }

        _mapPeriod = period;
    }

    // Under the lock of the contract: its minute is over, by its end or by the end of the subscription.
    private void EndMinute(OrderBookContract contract)
    {
        if (contract.Minute is { } minute)
        {
            _endedMinutes.Enqueue(minute);
            contract.Minute = null;
        }
    }

    // Under the lock of the contract: its column of five minutes is over, by its end or by the end of the subscription.
    private void EndMap(OrderBookContract contract)
    {
        if (contract.Map?.ToColumn() is { } column)
        {
            _endedColumns.Enqueue(column);
        }

        contract.Map = null;
    }

    // A book crossed on two samples in a row lost a change Bybit did not tell of: a new subscription brings a new snapshot. It is made
    // apart from the passes, which go on while Bybit answers. When Bybit refuses it, the contracts that lost their subscription with it
    // are detached, and the next read of the catalog subscribes to them.
    private async Task ResubscribeCrossedAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (OrderBookContract contract in _crossed.Reader.ReadAllAsync(stoppingToken))
            {
                logger.LogWarning("The order book of {Symbol} was crossed on two samples in a row; it is subscribed to again.", contract.Symbol);
                await ResubscribeAsync(contract, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The service stops.
        }
    }

    private async Task ResubscribeAsync(OrderBookContract contract, CancellationToken stoppingToken)
    {
        await _subscribing.WaitAsync(stoppingToken);

        try
        {
            if (_subscriptions.FirstOrDefault(subscription => subscription.Symbols.Contains(contract.Symbol)) is { } subscription)
            {
                await subscription.ResubscribeAsync(contract.Symbol, stoppingToken);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Subscribing to the order book of {Symbol} again failed; it is tried again later.", contract.Symbol);
            DetachUnsubscribed();
        }
        finally
        {
            _subscribing.Release();
        }
    }

    // Detaches the contracts no subscription has among its symbols any more.
    private void DetachUnsubscribed()
    {
        HashSet<string> subscribed = [.. _subscriptions.SelectMany(subscription => subscription.Symbols)];

        foreach (string symbol in _contracts.Keys.Where(symbol => !subscribed.Contains(symbol)))
        {
            Detach(symbol);
        }
    }

    // Every SaveSeconds: what the samples gave since the last time. A save that fails in a way it does not handle itself is logged, and
    // the next one goes on.
    private async Task SaveAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        OrderBookStreamSettings stream = settings.CurrentValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(stream.SaveSeconds), time, stoppingToken);

            try
            {
                await SaveMinutesAsync(stoppingToken);
                await SaveWallsAsync(stoppingToken);
                await SaveMapAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "A save of the order books failed; it is tried again at the next save.");
            }

            stream = settings.CurrentOrLastValid(stream, logger);
        }
    }

    // The minutes that ended, in a scope of their own. A save that fails is logged and sent again at the next save with what ended since:
    // a stored minute is replaced, so it is never counted twice.
    private async Task SaveMinutesAsync(CancellationToken stoppingToken)
    {
        while (_endedMinutes.TryDequeue(out OrderBookMinute? minute))
        {
            _unsavedMinutes[(minute.InstrumentId, minute.Time)] = minute;
        }

        if (_unsavedMinutes.Count == 0)
        {
            return;
        }

        try
        {
            await scopes.SendAsync(new SaveOrderBookMinutesCommand([.. _unsavedMinutes.Values]), stoppingToken);
            logger.LogDebug("Saved {Minutes} minutes of the order books of Bybit.", _unsavedMinutes.Count);
            _unsavedMinutes.Clear();
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Minutes} minutes of the order books failed; it is tried again at the next save.", _unsavedMinutes.Count);
        }
    }

    // The walls storage should hold as they are now, of the contracts subscribed to and of the ones whose subscription ended, in one
    // statement, a wall once by its key. A save that fails is logged; the walls stay to save, and the next save sends them as they are
    // then: a stored wall is replaced, so none is stored twice.
    private async Task SaveWallsAsync(CancellationToken stoppingToken)
    {
        DateTimeOffset now = time.GetUtcNow();

        while (_lostWalls.TryDequeue(out Wall? lost))
        {
            _unsavedLostWalls[Key(lost)] = lost;
        }

        var taken = new List<(OrderBookContract Contract, IReadOnlyList<Wall> Walls)>();

        foreach (OrderBookContract contract in _contracts.Values.Concat(_detached.Values).Distinct())
        {
            lock (contract.Lock)
            {
                IReadOnlyList<Wall> walls = contract.Walls.TakeToSave(now);

                if (walls.Count > 0)
                {
                    taken.Add((contract, walls));
                }
            }
        }

        var all = new Dictionary<(Guid, DateTimeOffset, OrderBookSide, decimal), Wall>(_unsavedLostWalls);

        foreach (Wall wall in taken.SelectMany(contract => contract.Walls))
        {
            all[Key(wall)] = wall;
        }

        if (all.Count == 0)
        {
            return;
        }

        try
        {
            await scopes.SendAsync(new SaveOrderBookWallsCommand([.. all.Values], now), stoppingToken);
            logger.LogDebug("Saved {Walls} walls of the order books of Bybit.", all.Count);
            _unsavedLostWalls.Clear();

            foreach ((OrderBookContract contract, IReadOnlyList<Wall> walls) in taken)
            {
                lock (contract.Lock)
                {
                    contract.Walls.Saved(walls);
                }
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Walls} walls of the order books failed; they are saved as they are then at the next save.", all.Count);
        }
    }

    // A wall is stored by its contract, start, side and price.
    private static (Guid, DateTimeOffset, OrderBookSide, decimal) Key(Wall wall)
    {
        return (wall.InstrumentId, wall.StartedAt, wall.Side, wall.Price);
    }

    // The columns of five minutes that ended, then the longer columns whose period ended with them, each in a scope of its own. The builds
    // are taken before the columns: a build the pass asked for comes after the columns it needs, so these are among the columns taken. A
    // save or a build that fails is logged and tried again at the next save, and no build is done before the columns are stored.
    private async Task SaveMapAsync(CancellationToken stoppingToken)
    {
        while (_builds.TryDequeue(out BuildOrderBookMapColumnsCommand? build))
        {
            _unbuilt.Add(build);
        }

        while (_endedColumns.TryDequeue(out OrderBookMapColumn? column))
        {
            _unsavedColumns[(column.InstrumentId, column.Time)] = column;
        }

        if (_unsavedColumns.Count > 0)
        {
            try
            {
                await scopes.SendAsync(new SaveOrderBookMapColumnsCommand([.. _unsavedColumns.Values]), stoppingToken);
                logger.LogDebug("Saved {Columns} columns of the maps of the order books of Bybit.", _unsavedColumns.Count);
                _unsavedColumns.Clear();
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Saving {Columns} columns of the maps failed; it is tried again at the next save.", _unsavedColumns.Count);

                return;
            }
        }

        while (_unbuilt.Count > 0)
        {
            BuildOrderBookMapColumnsCommand build = _unbuilt[0];

            try
            {
                await scopes.SendAsync(build, stoppingToken);
                logger.LogInformation("Built the {Interval} columns of the maps from {Time:O}.", build.Interval, build.Time);
                _unbuilt.RemoveAt(0);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Building the {Interval} columns of the maps from {Time:O} failed; it is tried again.", build.Interval, build.Time);

                return;
            }
        }
    }
}