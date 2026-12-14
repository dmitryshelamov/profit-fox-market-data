namespace ProfitFox.MarketData.Application.Ports.Candles;

/// <summary>
///     A trade of the archive of Bybit: when to the millisecond, at what price, how much of the base asset, and whether its taker bought.
/// </summary>
public sealed record BybitArchiveTrade(DateTimeOffset Time, decimal Price, decimal Size, bool TakerIsBuyer);