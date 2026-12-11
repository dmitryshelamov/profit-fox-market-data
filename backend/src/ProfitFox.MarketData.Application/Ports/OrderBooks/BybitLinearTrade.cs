namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     A trade of a linear contract of Bybit as its stream told it: when, at what price, how much of the base asset, and whether its
///     taker bought.
/// </summary>
public sealed record BybitLinearTrade(string Symbol, DateTimeOffset Time, decimal Price, decimal Size, bool TakerIsBuyer);