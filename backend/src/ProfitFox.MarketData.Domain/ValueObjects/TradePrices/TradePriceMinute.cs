namespace ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

/// <summary>
///     The trades of an instrument in one minute of UTC by price, a row a price it traded at, by ascending price.
/// </summary>
public sealed record TradePriceMinute
{
    public Guid InstrumentId { get; }

    /// <summary>
    ///     The start of the minute.
    /// </summary>
    public DateTimeOffset Time { get; }

    public IReadOnlyList<TradePriceRow> Rows { get; }

    public TradePriceMinute(Guid instrumentId, DateTimeOffset time, IReadOnlyList<TradePriceRow> rows)
    {
        InstrumentId = instrumentId;
        Time = time;
        Rows = rows;
    }
}