using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     What the collection of trades by price counted and did not store yet, for the reads: the collection serves it once it starts;
///     until then, and in an app without the collection, it is nothing.
/// </summary>
internal sealed class LiveTradePrices : ILiveTradePrices
{
    private volatile ILiveTradePrices? _source;

    public IReadOnlyList<TradePriceMinute> UnsavedMinutes(Guid instrumentId)
    {
        return _source?.UnsavedMinutes(instrumentId) ?? [];
    }

    public IReadOnlyList<LargeTrade> UnsavedLargeTrades(Guid instrumentId, decimal minTurnover)
    {
        return _source?.UnsavedLargeTrades(instrumentId, minTurnover) ?? [];
    }

    /// <summary>
    ///     From now on the reads take what <paramref name="source" /> counted.
    /// </summary>
    public void Serve(ILiveTradePrices source)
    {
        _source = source;
    }
}