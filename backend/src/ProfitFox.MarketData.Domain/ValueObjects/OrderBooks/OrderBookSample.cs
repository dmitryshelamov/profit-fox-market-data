namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     What a collected order book shows at one moment, a whole second of UTC: its best prices and their spread, its depth in the bands
///     of <see cref="BandPercents" /> around the mid, how far it reaches when a side is not visible whole, and what a market order of
///     <see cref="SlippageAmount" /> of the quote asset would pay over the mid. A book with a side empty gives no sample.
/// </summary>
public sealed record OrderBookSample
{
    /// <summary>
    ///     The bands of depth, in percent of the mid; constants, so the stored depths of any two moments compare.
    /// </summary>
    public static readonly IReadOnlyList<decimal> BandPercents = [0.25m, 0.5m, 1m, 2m, 5m];

    /// <summary>
    ///     The market order the slippage is of, in the quote asset: 1000 USDT.
    /// </summary>
    public const decimal SlippageAmount = 1000m;

    public DateTimeOffset Time { get; }

    /// <summary>
    ///     The best price to buy at: the highest one of the buy orders.
    /// </summary>
    public decimal Bid { get; }

    /// <summary>
    ///     The best price to sell at: the lowest one of the sell orders.
    /// </summary>
    public decimal Ask { get; }

    /// <summary>
    ///     Halfway between the best prices.
    /// </summary>
    public decimal Mid => (Bid + Ask) / 2;

    /// <summary>
    ///     The gap between the best prices over the mid.
    /// </summary>
    public decimal Spread => (Ask - Bid) / Mid;

    /// <summary>
    ///     The average price of a market buy of <see cref="SlippageAmount" /> over the sell orders, over the mid, minus one; null when
    ///     the visible sell orders are worth less.
    /// </summary>
    public decimal? BuySlippage { get; }

    /// <summary>
    ///     One minus the average price of a market sell of <see cref="SlippageAmount" /> over the buy orders, over the mid; null when the
    ///     visible buy orders are worth less.
    /// </summary>
    public decimal? SellSlippage { get; }

    /// <summary>
    ///     How far from the mid the buy orders reach, over the mid, when the side holds as many levels as the subscription gives and so
    ///     is not visible whole; null when it is.
    /// </summary>
    public decimal? BidReach { get; }

    /// <summary>
    ///     How far from the mid the sell orders reach, as <see cref="BidReach" />.
    /// </summary>
    public decimal? AskReach { get; }

    /// <summary>
    ///     The depth in each band of <see cref="BandPercents" />, narrowest first.
    /// </summary>
    public IReadOnlyList<OrderBookBand> Bands { get; }

    /// <summary>
    ///     What every visible level of both sides is worth, price times size, in the quote asset: the measure the threshold of a wall is a
    ///     share of.
    /// </summary>
    public decimal Turnover { get; }

    public OrderBookSample(
        DateTimeOffset time,
        decimal bid,
        decimal ask,
        decimal? buySlippage,
        decimal? sellSlippage,
        decimal? bidReach,
        decimal? askReach,
        IReadOnlyList<OrderBookBand> bands,
        decimal turnover)
    {
        Time = time;
        Bid = bid;
        Ask = ask;
        BuySlippage = buySlippage;
        SellSlippage = sellSlippage;
        BidReach = bidReach;
        AskReach = askReach;
        Bands = bands;
        Turnover = turnover;
    }
}