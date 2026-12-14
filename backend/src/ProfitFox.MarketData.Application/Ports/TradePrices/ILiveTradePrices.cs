using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Ports.TradePrices;

/// <summary>
///     What the collection of trades by price counted and did not store yet: the reads add it to what storage holds. Without a collection
///     running, nothing.
/// </summary>
public interface ILiveTradePrices
{
    /// <summary>
    ///     The minutes of the instrument not stored yet: the ones that go on and the ones closed whose save is to come or failed.
    /// </summary>
    IReadOnlyList<TradePriceMinute> UnsavedMinutes(Guid instrumentId);

    /// <summary>
    ///     The taker orders of the instrument of a turnover of <paramref name="minTurnover" /> or more not stored yet: the ones whose
    ///     second goes on and the ones taken whose save is to come or failed.
    /// </summary>
    IReadOnlyList<LargeTrade> UnsavedLargeTrades(Guid instrumentId, decimal minTurnover);
}