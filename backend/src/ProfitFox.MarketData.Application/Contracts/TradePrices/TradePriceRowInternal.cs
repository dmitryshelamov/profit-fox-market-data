namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     A row of prices of a candle or a profile: the price it starts at, a whole multiple of the step asked for, the volume in the base
///     asset of the trades the buyers and the sellers started in it, and how many of each.
/// </summary>
public sealed record TradePriceRowInternal(decimal Price, decimal BuyVolume, decimal SellVolume, int BuyCount, int SellCount);