using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;
using ProfitFox.MarketData.Application.Contracts.Instruments;
using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the trades of the perpetual contracts and the spot pairs of Bybit quoted in USDT by price while
///     <see cref="TradePriceStreamSettings" /> enable Bybit. The trades come from the stream of candles through <see cref="TradeRelay" />:
///     the collection subscribes to nothing of its own. Each trade of a listed instrument is summed into its minute by its price
///     (<see cref="TradePriceMinutes" />). The service wakes at every whole second of UTC; once <see cref="TradePriceStreamSettings.LateSeconds" />
///     have passed after the end of a minute, the minute is closed and saved with the minutes of every other instrument in one batch, the
///     settings are read again and the catalog with them for the instruments listed since. A batch that fails is saved again with the
///     next one, a minute at most <see cref="TradePriceStreamSettings.KeepMinutes" /> after its end; then it is dropped and logged, and
///     its day is left to the archive. A stop of the app loses the minutes not saved yet.
/// </summary>
internal sealed class TradePriceStreamBackgroundService(
    IServiceScopeFactory scopes,
    TradeRelay trades,
    IOptionsMonitor<TradePriceStreamSettings> settings,
    TimeProvider time,
    ILogger<TradePriceStreamBackgroundService> logger) : BackgroundService, IBybitTradeListener
{
    private const string Usdt = "USDT";

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    // The minutes that go on; the trades come on the threads of the stream, the closing on the thread of the service.
    private readonly Lock _lock = new Lock();

    // The closed minutes not stored yet, by instrument and minute, which only the thread of the service reads.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Minute), TradePriceMinute> _unsaved = [];

    // The collected instruments by category and symbol, replaced whole at each read of the catalog; none while the collection is off.
    private volatile IReadOnlyDictionary<(BybitCategory Category, string Symbol), Guid> _instruments =
        new Dictionary<(BybitCategory Category, string Symbol), Guid>();

    private TradePriceMinutes _minutes = TradePriceMinutes.Create(TimeSpan.Zero);

    private TimeSpan _late;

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
        }
    }

    public void Heard(BybitCategory category, IReadOnlyCollection<string> symbols, DateTimeOffset since)
    {
    }

    public void Lost(BybitCategory category, IReadOnlyCollection<string> symbols)
    {
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        TradePriceStreamSettings stream = settings.CurrentValue;
        _late = TimeSpan.FromSeconds(stream.LateSeconds);
        _minutes = TradePriceMinutes.Create(_late);
        _closedBefore = MinuteRange.StartOfMinute(time.GetUtcNow() - _late);
        trades.Listen(this);
        await ReadCatalogAsync(stream, stoppingToken);

        DateTimeOffset? last = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset second = OrderBookStreamBackgroundService.NextSecond(time.GetUtcNow(), last);
            await time.DelayUntilAsync(second, stoppingToken);
            last = second;

            try
            {
                if (MinuteRange.StartOfMinute(second - _late) > _closedBefore)
                {
                    stream = settings.CurrentOrLastValid(stream, logger);
                    await SaveMinutesAsync(second, stream, stoppingToken);
                    await ReadCatalogAsync(stream, stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "The second {Second:O} of the collection of trades by price failed; the next one goes on.", second);
            }
        }
    }

    // The instruments to collect: the listed perpetual contracts and spot pairs quoted in USDT; none while the collection is off. When the
    // catalog cannot be read, the instruments stay as they were, and it is read again at the next minute.
    private async Task ReadCatalogAsync(TradePriceStreamSettings stream, CancellationToken stoppingToken)
    {
        if (!stream.Bybit.Enabled)
        {
            _instruments = new Dictionary<(BybitCategory Category, string Symbol), Guid>();

            return;
        }

        IReadOnlyCollection<InstrumentInternal> instruments = await scopes.InstrumentsOrNoneAsync(Exchange.Bybit, logger, stoppingToken);

        if (instruments.Count == 0)
        {
            return;
        }

        _instruments = instruments
            .Where(instrument => instrument.DelistedAt is null)
            .Select(instrument => (instrument.Id, Listing: (BybitListedInstrumentInternal)instrument.Listing))
            .Where(instrument => IsCollected(instrument.Listing))
            .ToDictionary(instrument => (instrument.Listing.Category, instrument.Listing.Symbol), instrument => instrument.Id);
    }

    private static bool IsCollected(BybitListedInstrumentInternal listing)
    {
        return listing is { Category: BybitCategory.Spot, QuoteAsset: Usdt }
            or { Category: BybitCategory.Linear, ContractType: BybitContractType.LinearPerpetual, QuoteAsset: Usdt };
    }

    // The minutes closed at this second join the ones a save failed for, which are dropped once they are KeepMinutes past their end, and
    // all of them are saved in one batch, in a scope of its own. A save that fails is logged and sent again at the next minute.
    private async Task SaveMinutesAsync(DateTimeOffset second, TradePriceStreamSettings stream, CancellationToken stoppingToken)
    {
        lock (_lock)
        {
            foreach (TradePriceMinute minute in _minutes.Close(second))
            {
                _unsaved[(minute.InstrumentId, minute.Time)] = minute;
            }
        }

        _closedBefore = MinuteRange.StartOfMinute(second - _late);
        DropExpired(second, TimeSpan.FromMinutes(stream.KeepMinutes));

        if (_unsaved.Count == 0)
        {
            return;
        }

        try
        {
            await scopes.SendAsync(new SaveTradePriceMinutesCommand([.. _unsaved.Values]), stoppingToken);
            logger.LogDebug("Saved {Minutes} minutes by price of Bybit.", _unsaved.Count);
            _unsaved.Clear();
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Minutes} minutes by price failed; it is tried again at the next minute.", _unsaved.Count);
        }
    }

    private void DropExpired(DateTimeOffset second, TimeSpan keep)
    {
        (Guid InstrumentId, DateTimeOffset Minute)[] expired = [.. _unsaved.Keys.Where(key => key.Minute + Minute + keep < second)];

        if (expired.Length == 0)
        {
            return;
        }

        foreach ((Guid InstrumentId, DateTimeOffset Minute) key in expired)
        {
            _unsaved.Remove(key);
        }

        logger.LogError(
            "{Minutes} minutes by price from {First:O} could not be saved for {Keep}; they are dropped, and their days are left to the archive.",
            expired.Length,
            expired.Min(key => key.Minute),
            keep);
    }
}