namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     The candles of a read of the footprint, the newest first.
/// </summary>
public sealed record FootprintInternal(IReadOnlyList<FootprintCandleInternal> Candles);