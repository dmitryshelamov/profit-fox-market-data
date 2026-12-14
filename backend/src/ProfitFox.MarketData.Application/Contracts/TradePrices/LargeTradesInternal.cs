namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     A page of large orders and the cursor to ask the next one with, null when there is none.
/// </summary>
public sealed record LargeTradesInternal(IReadOnlyList<LargeTradeInternal> Items, string? Next);