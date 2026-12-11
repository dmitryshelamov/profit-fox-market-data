using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Contracts.OrderBooks.Converters;

public static class OrderBookInternalConverter
{
    /// <summary>
    ///     The book of now from the last sample of a collected book, with its walls from the farthest ask to the farthest bid.
    /// </summary>
    public static OrderBookInternal ToInternal(this LiveOrderBook book)
    {
        return book.Sample.ToInternal(book.WallThreshold, [.. book.Walls.OrderByDescending(wall => wall.Price).Select(wall => wall.ToInternal())]);
    }

    /// <summary>
    ///     The book of now from a sample of a book that is not collected, as a snapshot of a spot pair: it has no walls.
    /// </summary>
    public static OrderBookInternal ToInternal(this OrderBookSample sample)
    {
        return sample.ToInternal(wallThreshold: null, []);
    }

    private static OrderBookInternal ToInternal(this OrderBookSample sample, decimal? wallThreshold, IReadOnlyList<WallInternal> walls)
    {
        return new OrderBookInternal(
            sample.Time,
            sample.Bid,
            sample.Ask,
            (double)sample.Spread,
            (double?)sample.BuySlippage,
            (double?)sample.SellSlippage,
            (double?)sample.BidReach,
            (double?)sample.AskReach,
            [.. sample.Bands.Select(band => new OrderBookBandInternal(band.Percent, (double?)band.Bid, (double?)band.Ask))],
            wallThreshold,
            walls);
    }
}