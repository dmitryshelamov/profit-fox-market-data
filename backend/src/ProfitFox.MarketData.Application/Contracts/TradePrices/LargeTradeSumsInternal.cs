namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The large orders of the last 60 seconds, 5 minutes, hour and 24 hours.
/// </summary>
public sealed record LargeTradeSumsInternal(IReadOnlyList<LargeTradeSumInternal> Windows);