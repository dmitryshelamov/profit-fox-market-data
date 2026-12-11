namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     The depth of an order book in a band around its mid: what the levels of each side no farther than <see cref="Percent" /> percent
///     of the mid from it are worth, price times size, in the quote asset, the edge of the band included. A side that is not visible
///     out to the edge of the band has no depth in it rather than the sum of the part it shows.
/// </summary>
public sealed record OrderBookBand
{
    public decimal Percent { get; }

    public decimal? Bid { get; }

    public decimal? Ask { get; }

    public OrderBookBand(decimal percent, decimal? bid, decimal? ask)
    {
        Percent = percent;
        Bid = bid;
        Ask = ask;
    }
}