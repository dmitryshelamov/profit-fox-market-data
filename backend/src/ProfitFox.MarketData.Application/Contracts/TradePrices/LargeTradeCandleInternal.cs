namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The large orders of a candle: when it opens, the turnover of the buys and of the sells, and how many of each.
/// </summary>
public sealed record LargeTradeCandleInternal(DateTimeOffset Time, decimal BuyTurnover, decimal SellTurnover, int BuyCount, int SellCount);