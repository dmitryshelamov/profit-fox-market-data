namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The large orders of the last <c>seconds</c> up to the read: the turnover of the buys and of the sells, and how many of each.
/// </summary>
public sealed record LargeTradeSumInternal(int Seconds, decimal BuyTurnover, decimal SellTurnover, int BuyCount, int SellCount);