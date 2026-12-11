using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The column of five minutes of the map of an order book while its period goes on: the samples of the period summed row by row.
/// </summary>
public sealed class OrderBookMapAccumulator : AggregateRoot
{
    // The value of each row of a side summed over the samples.
    private readonly Dictionary<int, double> _bids = [];

    private readonly Dictionary<int, double> _asks = [];

    public Guid InstrumentId { get; }

    /// <summary>
    ///     The start of the five minutes.
    /// </summary>
    public DateTimeOffset Time { get; }

    public int Samples { get; private set; }

    private OrderBookMapAccumulator(Guid instrumentId, DateTimeOffset time)
    {
        InstrumentId = instrumentId;
        Time = time;
    }

    /// <summary>
    ///     The column of the five minutes that start at <paramref name="time" />, with no sample yet.
    /// </summary>
    public static OrderBookMapAccumulator Start(Guid instrumentId, DateTimeOffset time)
    {
        return new OrderBookMapAccumulator(instrumentId, time);
    }

    /// <summary>
    ///     Adds the levels of the book no farther than <see cref="OrderBookMapGrid.Range" /> of the mid of the sample from it.
    /// </summary>
    public void Add(OrderBook book, OrderBookSample sample)
    {
        var bids = new RowSum(_bids);
        book.VisitNear(OrderBookSide.Bid, sample.Mid, OrderBookMapGrid.Range, bids.Add);
        bids.Flush();
        var asks = new RowSum(_asks);
        book.VisitNear(OrderBookSide.Ask, sample.Mid, OrderBookMapGrid.Range, asks.Add);
        asks.Flush();
        Samples++;
    }

    /// <summary>
    ///     The column of the five minutes from the samples so far; none without a sample.
    /// </summary>
    public OrderBookMapColumn? ToColumn()
    {
        if (Samples == 0)
        {
            return null;
        }

        (int bidFrom, double[] bids) = OrderBookMapColumn.Rows(Mean(_bids));
        (int askFrom, double[] asks) = OrderBookMapColumn.Rows(Mean(_asks));

        return new OrderBookMapColumn(InstrumentId, MapInterval.FiveMinutes, Time, Samples, bidFrom, bids, askFrom, asks);
    }

    private Dictionary<int, double> Mean(Dictionary<int, double> rows)
    {
        return rows.ToDictionary(row => row.Key, row => row.Value / Samples);
    }

    // The levels of a side come in the order of their prices, so the levels of a row come one after another: the row is found again only
    // when a price leaves the one before, and its sum goes to the rows once it is done.
    private sealed class RowSum(Dictionary<int, double> rows)
    {
        private int _row;
        private double _low = double.MaxValue;
        private double _high = double.MinValue;
        private double _sum;

        public void Add(decimal price, decimal size)
        {
            double at = (double)price;

            if (at < _low || at >= _high)
            {
                Flush();
                _row = OrderBookMapGrid.Row(price);
                _low = OrderBookMapGrid.Bottom(_row);
                _high = OrderBookMapGrid.Bottom(_row + 1);
            }

            _sum += at * (double)size;
        }

        public void Flush()
        {
            if (_sum != 0)
            {
                rows[_row] = rows.GetValueOrDefault(_row) + _sum;
                _sum = 0;
            }
        }
    }
}