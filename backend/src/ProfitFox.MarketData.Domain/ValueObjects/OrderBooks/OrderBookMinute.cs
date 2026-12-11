using ProfitFox.MarketData.Domain.ValueObjects.Candles;

namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     The order book of an instrument over the minute that starts at <see cref="Time" />: how many samples of the collected book there
///     were, and the mean of each value of a sample over the samples it was in. A minute without samples is not kept.
/// </summary>
public sealed record OrderBookMinute
{
    /// <summary>
    ///     The id of the instrument in the catalog the book is of.
    /// </summary>
    public Guid InstrumentId { get; }

    public DateTimeOffset Time { get; }

    /// <summary>
    ///     Up to 60: one a second the book was collected.
    /// </summary>
    public int Samples { get; }

    public OrderBookMean Spread { get; }

    public OrderBookMean BuySlippage { get; }

    public OrderBookMean SellSlippage { get; }

    public OrderBookMean BidReach { get; }

    public OrderBookMean AskReach { get; }

    /// <summary>
    ///     The depth of the buy orders in each band of <see cref="OrderBookSample.BandPercents" />, narrowest first.
    /// </summary>
    public IReadOnlyList<OrderBookMean> BidDepths { get; }

    /// <summary>
    ///     The depth of the sell orders in each band, as <see cref="BidDepths" />.
    /// </summary>
    public IReadOnlyList<OrderBookMean> AskDepths { get; }

    /// <exception cref="ArgumentException">The time is inside a minute, or a list of depths is not one a band.</exception>
    public OrderBookMinute(
        Guid instrumentId,
        DateTimeOffset time,
        int samples,
        OrderBookMean spread,
        OrderBookMean buySlippage,
        OrderBookMean sellSlippage,
        OrderBookMean bidReach,
        OrderBookMean askReach,
        IReadOnlyList<OrderBookMean> bidDepths,
        IReadOnlyList<OrderBookMean> askDepths)
    {
        if (time != MinuteRange.StartOfMinute(time))
        {
            throw new ArgumentException($"A minute of a book starts at the start of a minute, not at {time:O}.", nameof(time));
        }

        if (bidDepths.Count != OrderBookSample.BandPercents.Count || askDepths.Count != OrderBookSample.BandPercents.Count)
        {
            throw new ArgumentException("A minute of a book has a depth a band on each side.", nameof(bidDepths));
        }

        InstrumentId = instrumentId;
        Time = time;
        Samples = samples;
        Spread = spread;
        BuySlippage = buySlippage;
        SellSlippage = sellSlippage;
        BidReach = bidReach;
        AskReach = askReach;
        BidDepths = bidDepths;
        AskDepths = askDepths;
    }

    /// <summary>
    ///     The minute of the instrument that starts at <paramref name="time" />, with no sample yet.
    /// </summary>
    public static OrderBookMinute Start(Guid instrumentId, DateTimeOffset time)
    {
        OrderBookMean[] none = [.. OrderBookSample.BandPercents.Select(_ => OrderBookMean.None)];

        return new OrderBookMinute(
            instrumentId,
            time,
            samples: 0,
            OrderBookMean.None,
            OrderBookMean.None,
            OrderBookMean.None,
            OrderBookMean.None,
            OrderBookMean.None,
            none,
            none);
    }

    /// <summary>
    ///     The minute with one more sample counted.
    /// </summary>
    public OrderBookMinute Add(OrderBookSample sample)
    {
        return new OrderBookMinute(
            InstrumentId,
            Time,
            Samples + 1,
            Spread.Add(sample.Spread),
            BuySlippage.Add(sample.BuySlippage),
            SellSlippage.Add(sample.SellSlippage),
            BidReach.Add(sample.BidReach),
            AskReach.Add(sample.AskReach),
            [.. BidDepths.Select((depth, band) => depth.Add(sample.Bands[band].Bid))],
            [.. AskDepths.Select((depth, band) => depth.Add(sample.Bands[band].Ask))]);
    }
}