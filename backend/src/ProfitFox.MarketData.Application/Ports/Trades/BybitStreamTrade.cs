using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;

namespace ProfitFox.MarketData.Application.Ports.Trades;

/// <summary>
///     A trade of Bybit as its stream told it: of what category and symbol, when to the millisecond, at what price, how much of the base
///     asset, and whether its taker bought.
/// </summary>
public sealed record BybitStreamTrade(BybitCategory Category, string Symbol, DateTimeOffset Time, decimal Price, decimal Size, bool TakerIsBuyer);