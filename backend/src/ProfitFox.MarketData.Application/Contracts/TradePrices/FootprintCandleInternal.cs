namespace ProfitFox.MarketData.Application.Contracts.TradePrices;

/// <summary>
///     A candle of the footprint: when it opens, whether all its minutes were collected whole, the sums of its trades, and its rows by
///     ascending price, none when no step was asked for.
/// </summary>
public sealed record FootprintCandleInternal(
    DateTimeOffset Time,
    bool Covered,
    decimal BuyVolume,
    decimal SellVolume,
    int BuyCount,
    int SellCount,
    IReadOnlyList<TradePriceRowInternal> Rows);