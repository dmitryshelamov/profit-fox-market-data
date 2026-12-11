using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The column of five minutes of the map of an order book while its period goes on: the samples of the period summed row by row.
/// </summary>
public sealed class OrderBookMapAccumulator : AggregateRoot
{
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
        throw new NotImplementedException();
    }

    /// <summary>
    ///     The column of the five minutes from the samples so far; none without a sample.
    /// </summary>
    public OrderBookMapColumn? ToColumn()
    {
        throw new NotImplementedException();
    }
}