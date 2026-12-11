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
        int samples = columns.Sum(column => column.Samples);

        if (samples == 0)
        {
            return null;
        }

        (int bidFrom, double[] bids) = Combine(columns, OrderBookSide.Bid, samples);
        (int askFrom, double[] asks) = Combine(columns, OrderBookSide.Ask, samples);

        return new OrderBookMapColumn(columns.First().InstrumentId, interval, time, samples, bidFrom, bids, askFrom, asks);
    }

    /// <summary>
    ///     The value of the row on the side; nothing for a row outside the column.
    /// </summary>
    public double ValueAt(OrderBookSide side, int row)
    {
        (int from, IReadOnlyList<double> values) = side == OrderBookSide.Bid ? (BidFrom, Bids) : (AskFrom, Asks);

        return row >= from && row < from + values.Count ? values[row - from] : 0;
    }

    /// <summary>
    ///     The rows of the values summed by row, from the lowest to the highest one there is, a row without a value as nothing.
    /// </summary>
    public static (int From, double[] Values) Rows(IReadOnlyDictionary<int, double> rows)
    {
        if (rows.Count == 0)
        {
            return (0, []);
        }

        int from = rows.Keys.Min();
        var values = new double[rows.Keys.Max() - from + 1];

        foreach ((int row, double value) in rows)
        {
            values[row - from] = value;
        }

        return (from, values);
    }

    // The rows of a side over the columns, each value weighted by the samples of its column.
    private static (int From, double[] Values) Combine(IReadOnlyCollection<OrderBookMapColumn> columns, OrderBookSide side, int samples)
    {
        var rows = new Dictionary<int, double>();

        foreach (OrderBookMapColumn column in columns)
        {
            (int from, IReadOnlyList<double> values) = side == OrderBookSide.Bid ? (column.BidFrom, column.Bids) : (column.AskFrom, column.Asks);

            for (var index = 0; index < values.Count; index++)
            {
                rows[from + index] = rows.GetValueOrDefault(from + index) + values[index] * column.Samples / samples;
            }
        }

        return Rows(rows);
    }
}