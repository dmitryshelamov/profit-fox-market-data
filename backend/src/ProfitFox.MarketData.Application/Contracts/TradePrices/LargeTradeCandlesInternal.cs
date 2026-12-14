namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The candles of the large orders, the newest first.
/// </summary>
public sealed record LargeTradeCandlesInternal(IReadOnlyList<LargeTradeCandleInternal> Candles);