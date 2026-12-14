namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The profile of volume of a period: the share of its minutes collected whole, from 0 to 1, and its rows by ascending price.
/// </summary>
public sealed record TradeProfileInternal(decimal CoveredShare, IReadOnlyList<TradePriceRowInternal> Rows);