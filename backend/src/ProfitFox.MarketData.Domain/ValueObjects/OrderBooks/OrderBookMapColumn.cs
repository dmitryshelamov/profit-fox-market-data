using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     A column of the map of the order book of an instrument: over the period of <see cref="Interval" /> that starts at
///     <see cref="Time" />, what the levels of each side in each row of <see cref="OrderBookMapGrid" /> were worth, price times size in the
///     quote asset, on average over the <see cref="Samples" /> of the period; a row that a sample did not have counts as nothing for it.
///     The rows of a side go up from <see cref="BidFrom" /> and <see cref="AskFrom" /> one after another.
/// </summary>
public sealed record OrderBookMapColumn
{
    /// <summary>
    ///     The id of the instrument in the catalog the book is of.
    /// </summary>
    public Guid InstrumentId { get; }

    public MapInterval Interval { get; }

    public DateTimeOffset Time { get; }

    public int Samples { get; }

    /// <summary>
    ///     The number of the row of the first value of <see cref="Bids" />.
    /// </summary>
    public int BidFrom { get; }

    public IReadOnlyList<double> Bids { get; }

    /// <summary>
    ///     The number of the row of the first value of <see cref="Asks" />.
    /// </summary>
    public int AskFrom { get; }

    public IReadOnlyList<double> Asks { get; }

    public OrderBookMapColumn(
        Guid instrumentId,
        MapInterval interval,
        DateTimeOffset time,
        int samples,
        int bidFrom,
        IReadOnlyList<double> bids,
        int askFrom,
        IReadOnlyList<double> asks)
    {
        InstrumentId = instrumentId;
        Interval = interval;
        Time = time;
        Samples = samples;
        BidFrom = bidFrom;
        Bids = bids;
        AskFrom = askFrom;
        Asks = asks;
    }

    /// <summary>
    ///     The column of the period of <paramref name="interval" /> that starts at <paramref name="time" />, built from the columns of the
    ///     shorter periods inside it: each row the mean of their values weighted by their samples, which is the mean over every sample of
    ///     the period; none when there are none.
    /// </summary>
    public static OrderBookMapColumn? Combine(IReadOnlyCollection<OrderBookMapColumn> columns, MapInterval interval, DateTimeOffset time)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     The value of the row on the side; nothing for a row outside the column.
    /// </summary>
    public double ValueAt(OrderBookSide side, int row)
    {
        throw new NotImplementedException();
    }
}