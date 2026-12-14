using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradePrices.AddTradePriceCoverage;
using ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;
using ProfitFox.MarketData.Application.Commands.TradePrices.SaveLargeTrades;
using ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;
using ProfitFox.MarketData.Application.Contracts.Instruments;
using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the trades of the perpetual contracts and the spot pairs of Bybit quoted in USDT by price while
///     <see cref="TradePriceStreamSettings" /> enable Bybit. The trades come from the stream of candles through <see cref="TradeRelay" />:
///     the collection subscribes to nothing of its own. Each trade of a listed instrument is summed into its minute by its price
///     (<see cref="TradePriceMinutes" />). The service wakes at every whole second of UTC; once <see cref="TradePriceStreamSettings.LateSeconds" />
///     have passed after the end of a minute, the minute is closed and saved with the minutes of every other instrument in one batch, the
///     settings are read again and the catalog with them for the instruments listed since. Once the minutes of an hour that ended are
///     stored, the hour is built from them for every instrument, and a day from its hours after its last hour; at its start the service
///     builds again the ended hours of the day and of the day before, and that day, which a stop may have left unbuilt; a minute step makes
///     at most twelve builds, in the order the periods ended, so a queue of them never holds the saving of the minutes. A minute, and
///     its coverage, is kept KeepMinutes from when it was closed, however long the step before it took. The trades are joined into
///     taker orders as well (<see cref="TakerOrders" />): at every second, apart from the saving of minutes and the building of hours,
///     which go on beside the seconds, the orders whose second ended with a turnover of
///     <see cref="TradePriceStreamSettings.LargeTradeMinTurnover" /> or more are saved, so an order is stored about a second after it
///     came; a save that fails goes again at the next second, an order at most KeepMinutes after its time. A batch that fails is saved again with the
///     next one, a minute at most <see cref="TradePriceStreamSettings.KeepMinutes" /> after its end; then it is dropped and logged, and
///     its day is left to the archive. A stop of the app loses the minutes not saved yet.
///     A minute is collected whole when the stream heard the trades of its instrument and the collection counted them from its start until
///     it was closed (<see cref="TradePriceCoverage" />): the relay tells when the trades of a symbol are heard and lost, and an instrument
///     the collection starts to count, at its start or once it is listed, is counted from that moment. The minutes collected whole are
///     added to the coverage once their rows are stored; a minute dropped unsaved takes the ranges up to it with it. What is counted and not
///     stored yet, the minutes and the large orders, is served to the reads through <see cref="LiveTradePrices" />.
/// </summary>
internal sealed class TradePriceStreamBackgroundService(
    IServiceScopeFactory scopes,
    TradeRelay trades,
    IOptionsMonitor<TradePriceStreamSettings> settings,
    LiveTradePrices live,
    TradePriceMetrics metrics,
    TimeProvider time,
    ILogger<TradePriceStreamBackgroundService> logger) : BackgroundService, IBybitTradeListener, ILiveTradePrices
{
    private const string Usdt = "USDT";

    // The builds a minute step makes at most: the start asks for up to 49 (two days of hours and a day), which go in five steps, and
    // an hour that ends meanwhile is built after them. Twelve builds of the whole market take about a second on a laptop (an hour of
    // 252 000 rows of minutes 79 ms, a day of a million rows of hours 535 ms, see the design, decision 4), so a step stays well inside
    // its minute on the server even on a busy day.
    private const int MaxBuildsPerStep = 12;

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    // The minutes that go on; the trades come on the threads of the stream, the closing on the thread of the service.
    private readonly Lock _lock = new Lock();

    // The closed minutes not stored yet, by instrument and minute, under the lock: the reads take them too.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Minute), TradePriceMinute> _unsaved = [];

    // When each of them was closed: a minute is kept KeepMinutes from then, however late a step that was held closed it.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Minute), DateTimeOffset> _unsavedSince = [];

    // The hours and days that ended and are not built yet, in the order they ended, which only the thread of the service reads.
    private readonly List<BuildTradePricePeriodCommand> _unbuilt = [];

    // The taker orders that go on; the trades come on the threads of the stream, the taking on the thread of the service.
    private readonly TakerOrders _orders = TakerOrders.Create();

    // The large orders taken and not stored yet, by instrument, time and side, which only the thread of the service reads.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Time, TradeSide Side), LargeTrade> _unsavedLarge = [];

    // The symbols the stream hears now and since when, and since when each collected instrument is counted; under the lock.
    private readonly Dictionary<(BybitCategory Category, string Symbol), DateTimeOffset> _heard = [];

    private readonly Dictionary<Guid, DateTimeOffset> _countedSince = [];

    // The closed minutes collected whole whose rows are not stored yet, or whose coverage is not; only the thread of the service reads
    // them.
    private readonly List<(CoveredMinutes Range, DateTimeOffset ClosedAt)> _uncovered = [];

    private TradePriceCoverage _coverage = TradePriceCoverage.Create(DateTimeOffset.MinValue);

    // The collected instruments by category and symbol, replaced whole at each read of the catalog; none while the collection is off.
    private volatile IReadOnlyDictionary<(BybitCategory Category, string Symbol), Guid> _instruments =
        new Dictionary<(BybitCategory Category, string Symbol), Guid>();

    private TradePriceMinutes _minutes = TradePriceMinutes.Create(TimeSpan.Zero, DateTimeOffset.MinValue);

    private TimeSpan _late;

    // The settings the last minute step read; the seconds take the threshold of the large orders and their keeping from them.
    private volatile TradePriceStreamSettings _stream = new TradePriceStreamSettings();

    // The minutes before this one were closed at the last second.
    private DateTimeOffset _closedBefore;

    public void Traded(BybitStreamTrade trade)
    {
        if (!_instruments.TryGetValue((trade.Category, trade.Symbol), out Guid instrumentId))
        {
            return;
        }

        lock (_lock)
        {
            _minutes.Count(instrumentId, trade.Time, trade.Price, trade.Size, trade.TakerIsBuyer);
            _orders.Count(instrumentId, trade.Time, trade.Price, trade.Size, trade.TakerIsBuyer);
        }

        metrics.Traded();
    }

    public IReadOnlyList<TradePriceMinute> UnsavedMinutes(Guid instrumentId)
    {
        lock (_lock)
        {
            return [.. _minutes.Open(instrumentId), .. _unsaved.Values.Where(minute => minute.InstrumentId == instrumentId)];
        }
    }

    public IReadOnlyList<LargeTrade> UnsavedLargeTrades(Guid instrumentId, decimal minTurnover)
    {
        lock (_lock)
        {
            var trades = _unsavedLarge.Values
                .Where(trade => trade.InstrumentId == instrumentId && trade.Turnover >= minTurnover)
                .ToDictionary(trade => (trade.Time, trade.Side));

            // An order a late fill changed since it was taken is told as it is now.
            foreach (LargeTrade pending in _orders.Pending(instrumentId, minTurnover))
            {
                trades[(pending.Time, pending.Side)] = pending;
            }

            return [.. trades.Values];
        }
    }

    // The instruments are read under the lock, as the catalog changes them under it: a symbol heard or lost while an instrument comes
    // or goes is watched or lost by one of the two.
    public void Heard(BybitCategory category, IReadOnlyCollection<string> symbols, DateTimeOffset since)
    {
        lock (_lock)
        {
            foreach (string symbol in symbols)
            {
                _heard[(category, symbol)] = since;

                if (_instruments.TryGetValue((category, symbol), out Guid instrumentId) && _countedSince.TryGetValue(instrumentId, out DateTimeOffset counted))
                {
                    _coverage.Watch(instrumentId, since > counted ? since : counted);
                }
            }
        }
    }

    public void Lost(BybitCategory category, IReadOnlyCollection<string> symbols)
    {
        lock (_lock)
        {
            foreach (string symbol in symbols)
            {
                _heard.Remove((category, symbol));

                if (_instruments.TryGetValue((category, symbol), out Guid instrumentId))
                {
                    _coverage.Lose(instrumentId);
                }
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        TradePriceStreamSettings stream = settings.CurrentValue;
        _late = TimeSpan.FromSeconds(stream.LateSeconds);
        _closedBefore = MinuteRange.StartOfMinute(time.GetUtcNow() - _late);
        _minutes = TradePriceMinutes.Create(_late, _closedBefore);
        _coverage = TradePriceCoverage.Create(_closedBefore);

        // A stop may have left an hour or a day that ended unbuilt, or a build that failed: the ended hours of today and of the day before
        // and that day are built again once the first minute is saved. A build replaces what it built before.
        if (stream.Bybit.Enabled)
        {
            var today = new DateTimeOffset(_closedBefore.UtcDateTime.Date, TimeSpan.Zero);
            Ended(today.AddDays(-1), _closedBefore);
        }

        trades.Listen(this);
        live.Serve(this);
        await ReadCatalogAsync(stream, stoppingToken);

        _stream = stream;
        DateTimeOffset? last = null;
        Task minuteStep = Task.CompletedTask;

        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset second;

            try
            {
                second = OrderBookStreamBackgroundService.NextSecond(time.GetUtcNow(), last);
                await time.DelayUntilAsync(second, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            last = second;

            try
            {
                await SaveLargeAsync(second, _stream, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "The large orders of {Second:O} failed; the next second goes on.", second);
            }

            // The minutes are saved and their hours built apart from the seconds, so a build that waits on storage holds no large order
            // back; the next minute step starts once this one is over.
            if (minuteStep.IsCompleted && MinuteRange.StartOfMinute(second - _late) > _closedBefore)
            {
                minuteStep = MinuteStepAsync(second, stoppingToken);
            }
        }

        await minuteStep;
    }

    // A minute closed: its rows saved, its coverage added, the hours and days that ended built, the settings and the catalog read again.
    private async Task MinuteStepAsync(DateTimeOffset second, CancellationToken stoppingToken)
    {
        try
        {
            TradePriceStreamSettings stream = settings.CurrentOrLastValid(_stream, logger);
            _stream = stream;

            if (await SaveMinutesAsync(second, stream, stoppingToken))
            {
                await CoverAsync(second, TimeSpan.FromMinutes(stream.KeepMinutes), stoppingToken);
                await BuildAsync(stoppingToken);
            }

            await ReadCatalogAsync(stream, stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The minute step of {Second:O} of the collection of trades by price failed; the next one goes on.", second);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The service stops.
        }
    }

    // The instruments to collect: the listed perpetual contracts and spot pairs quoted in USDT; none while the collection is off. When the
    // catalog cannot be read, the instruments stay as they were, and it is read again at the next minute.
    private async Task ReadCatalogAsync(TradePriceStreamSettings stream, CancellationToken stoppingToken)
    {
        if (!stream.Bybit.Enabled)
        {
            Collect(new Dictionary<(BybitCategory Category, string Symbol), Guid>());

            return;
        }

        IReadOnlyCollection<InstrumentInternal> instruments = await scopes.InstrumentsOrNoneAsync(Exchange.Bybit, logger, stoppingToken);

        if (instruments.Count == 0)
        {
            return;
        }

        Collect(
            instruments
                .Where(instrument => instrument.DelistedAt is null)
                .Select(instrument => (instrument.Id, Listing: (BybitListedInstrumentInternal)instrument.Listing))
                .Where(instrument => IsCollected(instrument.Listing))
                .ToDictionary(instrument => (instrument.Listing.Category, instrument.Listing.Symbol), instrument => instrument.Id));
    }

    // The instruments counted from now on: one new to the collection is counted from now, and collected whole from the next minute if its
    // trades are heard; one no longer collected is not watched.
    private void Collect(Dictionary<(BybitCategory Category, string Symbol), Guid> instruments)
    {
        lock (_lock)
        {
            _instruments = instruments;
            DateTimeOffset now = time.GetUtcNow();
            HashSet<Guid> collected = [.. instruments.Values];

            foreach (Guid gone in _countedSince.Keys.Where(instrumentId => !collected.Contains(instrumentId)).ToArray())
            {
                _countedSince.Remove(gone);
                _coverage.Lose(gone);
            }

            foreach (((BybitCategory Category, string Symbol) key, Guid instrumentId) in instruments.Where(instrument => !_countedSince.ContainsKey(instrument.Value)))
            {
                _countedSince[instrumentId] = now;

                if (_heard.TryGetValue(key, out DateTimeOffset since))
                {
                    _coverage.Watch(instrumentId, since > now ? since : now);
                }
            }
        }
    }

    /// <summary>
    ///     Whether the trades of the listing are collected by price: a perpetual contract or a spot pair quoted in USDT.
    /// </summary>
    internal static bool IsCollected(BybitListedInstrumentInternal listing)
    {
        return listing is { Category: BybitCategory.Spot, QuoteAsset: Usdt }
            or { Category: BybitCategory.Linear, ContractType: BybitContractType.LinearPerpetual, QuoteAsset: Usdt };
    }

    // The minutes closed at this second join the ones a save failed for, which are dropped once they are KeepMinutes past their end, and
    // all of them are saved in one batch, in a scope of its own. A save that fails is logged and sent again at the next minute. The hours
    // and days that ended with the minutes closed wait to be built. True once no minute waits to be saved.
    private async Task<bool> SaveMinutesAsync(DateTimeOffset second, TradePriceStreamSettings stream, CancellationToken stoppingToken)
    {
        DateTimeOffset closedBefore = MinuteRange.StartOfMinute(second - _late);

        TradePriceMinute[] unsaved;

        lock (_lock)
        {
            foreach (TradePriceMinute minute in _minutes.Close(second))
            {
                _unsaved[(minute.InstrumentId, minute.Time)] = minute;
                _unsavedSince.TryAdd((minute.InstrumentId, minute.Time), second);
            }

            _uncovered.AddRange(_coverage.Close(closedBefore).Select(range => (range, second)));
            DropExpired(second, TimeSpan.FromMinutes(stream.KeepMinutes));
            unsaved = [.. _unsaved.Values];
        }

        // A collection that is off collects no minute, so it has no hour to build.
        if (stream.Bybit.Enabled)
        {
            Ended(_closedBefore, closedBefore);
        }

        _closedBefore = closedBefore;

        if (unsaved.Length == 0)
        {
            return true;
        }

        try
        {
            await scopes.SendAsync(new SaveTradePriceMinutesCommand(unsaved), stoppingToken);
            logger.LogDebug("Saved {Minutes} minutes by price of Bybit.", unsaved.Length);
            metrics.Saved(unsaved, time.GetUtcNow());

            lock (_lock)
            {
                _unsaved.Clear();
                _unsavedSince.Clear();
            }

            return true;
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Minutes} minutes by price failed; it is tried again at the next minute.", unsaved.Length);
            metrics.SaveFailed();

            return false;
        }
    }

    // The large orders whose second ended join the ones a save failed for, which are dropped once they are KeepMinutes old, and all of
    // them are saved in one batch, in a scope of its own. A save that fails is logged and sent again at the next second.
    private async Task SaveLargeAsync(DateTimeOffset second, TradePriceStreamSettings stream, CancellationToken stoppingToken)
    {
        (Guid InstrumentId, DateTimeOffset Time, TradeSide Side)[] expired;
        LargeTrade[] unsaved;

        lock (_lock)
        {
            foreach (LargeTrade trade in _orders.Take(second, stream.LargeTradeMinTurnover))
            {
                _unsavedLarge[(trade.InstrumentId, trade.Time, trade.Side)] = trade;
            }

            expired = [.. _unsavedLarge.Keys.Where(key => key.Time + TimeSpan.FromMinutes(stream.KeepMinutes) < second)];

            foreach ((Guid InstrumentId, DateTimeOffset Time, TradeSide Side) key in expired)
            {
                _unsavedLarge.Remove(key);
            }

            unsaved = [.. _unsavedLarge.Values];
        }

        if (expired.Length > 0)
        {
            logger.LogError(
                "{Trades} large orders could not be saved for {Keep} minutes; they are dropped, and their days are left to the archive.",
                expired.Length,
                stream.KeepMinutes);
        }

        if (unsaved.Length == 0)
        {
            return;
        }

        try
        {
            await scopes.SendAsync(new SaveLargeTradesCommand(unsaved), stoppingToken);
            metrics.SavedLarge(unsaved.Length);

            // Only the orders sent: one a late fill changed meanwhile is sent again.
            lock (_lock)
            {
                foreach (LargeTrade trade in unsaved)
                {
                    if (_unsavedLarge.TryGetValue((trade.InstrumentId, trade.Time, trade.Side), out LargeTrade? now) && now == trade)
                    {
                        _unsavedLarge.Remove((trade.InstrumentId, trade.Time, trade.Side));
                    }
                }
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Trades} large orders failed; it is tried again at the next second.", unsaved.Length);
            metrics.SaveFailed();
        }
    }

    // The minutes collected whole whose rows are stored, merged, in a scope of their own. An addition that fails is logged and tried
    // again at the next minute, a range at most KeepMinutes after its end; then it is dropped and logged: the archive covers its day.
    private async Task CoverAsync(DateTimeOffset second, TimeSpan keep, CancellationToken stoppingToken)
    {
        int stale = _uncovered.RemoveAll(range => range.ClosedAt + keep < second);

        if (stale > 0)
        {
            logger.LogError("{Ranges} ranges of the coverage of trades by price could not be added for {Keep}; they are dropped.", stale, keep);
        }

        if (_uncovered.Count == 0)
        {
            return;
        }

        IReadOnlyList<CoveredMinutes> covered = CoveredMinutes.Merge(_uncovered.Select(range => range.Range));

        try
        {
            await scopes.SendAsync(new AddTradePriceCoverageCommand(covered), stoppingToken);
            _uncovered.Clear();
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Adding {Ranges} ranges to the coverage of trades by price failed; it is tried again at the next minute.", covered.Count);
        }
    }

    // The hours that ended between the two moments, each followed by its day when it is the last hour of one.
    private void Ended(DateTimeOffset from, DateTimeOffset to)
    {
        for (DateTimeOffset end = new DateTimeOffset(from.UtcTicks - from.UtcTicks % Hour.Ticks, TimeSpan.Zero) + Hour; end <= to; end += Hour)
        {
            _unbuilt.Add(new BuildTradePricePeriodCommand(TradePricePeriod.Hour, end - Hour));

            if (end.TimeOfDay == TimeSpan.Zero)
            {
                _unbuilt.Add(new BuildTradePricePeriodCommand(TradePricePeriod.Day, end.AddDays(-1)));
            }
        }
    }

    // The hours and days that ended, in order, each in a scope of its own, once their minutes are stored; at most MaxBuildsPerStep a
    // minute step, the rest at the next ones. A build that fails is logged and tried again at the next minute, and the ones after it wait.
    private async Task BuildAsync(CancellationToken stoppingToken)
    {
        for (var built = 0; _unbuilt.Count > 0 && built < MaxBuildsPerStep; built++)
        {
            BuildTradePricePeriodCommand build = _unbuilt[0];

            try
            {
                await scopes.SendAsync(build, stoppingToken);
                logger.LogInformation("Built the {Period} by price from {Time:O}.", build.Period, build.Time);
                _unbuilt.RemoveAt(0);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Building the {Period} by price from {Time:O} failed; it is tried again at the next minute.", build.Period, build.Time);

                return;
            }
        }
    }

    // Under the lock.
    private void DropExpired(DateTimeOffset second, TimeSpan keep)
    {
        (Guid InstrumentId, DateTimeOffset Minute)[] expired = [.. _unsaved.Keys.Where(key => _unsavedSince[key] + keep < second)];

        if (expired.Length == 0)
        {
            return;
        }

        foreach ((Guid InstrumentId, DateTimeOffset Minute) key in expired)
        {
            _unsaved.Remove(key);
            _unsavedSince.Remove(key);
        }

        // Their minutes are not stored, so no range of their instruments up to them is collected whole.
        DateTimeOffset end = expired.Max(key => key.Minute) + Minute;
        _uncovered.RemoveAll(range => range.Range.From < end);

        logger.LogError(
            "{Minutes} minutes by price from {First:O} could not be saved for {Keep}; they are dropped, and their days are left to the archive.",
            expired.Length,
            expired.Min(key => key.Minute),
            keep);
    }
}