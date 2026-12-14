using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

/// <summary>
///     A taker order of an instrument large enough to be kept on its own: the trades of one side made at one millisecond, their volume of
///     the base asset, their turnover in the quote asset, its mean price, and how many trades it took.
/// </summary>
public sealed record LargeTrade
{
    public Guid InstrumentId { get; }

    public DateTimeOffset Time { get; }

    public TradeSide Side { get; }

    /// <summary>
    ///     The turnover divided by the volume.
    /// </summary>
    public decimal Price { get; }

    public decimal Volume { get; }

    public decimal Turnover { get; }

    public int Fills { get; }

    public LargeTrade(Guid instrumentId, DateTimeOffset time, TradeSide side, decimal price, decimal volume, decimal turnover, int fills)
    {
        InstrumentId = instrumentId;
        Time = time;
        Side = side;
        Price = price;
        Volume = volume;
        Turnover = turnover;
        Fills = fills;
    }
}