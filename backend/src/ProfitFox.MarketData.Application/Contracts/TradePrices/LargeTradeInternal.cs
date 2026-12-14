namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     A large taker order: when to the millisecond, its side, <c>Buy</c> or <c>Sell</c>, its mean price, its volume in the base asset,
///     its turnover in the quote asset and how many trades it took.
/// </summary>
public sealed record LargeTradeInternal(DateTimeOffset Time, string Side, decimal Price, decimal Volume, decimal Turnover, int Fills);