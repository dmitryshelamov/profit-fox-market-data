using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The walls of the order book of one contract, found on the samples of its collected book and the trades at their prices.
/// </summary>
public sealed class OrderBookWalls : AggregateRoot
{
    public Guid InstrumentId { get; }

    public WallRules Rules { get; }

    /// <summary>
    ///     What a level must be worth to become a wall, in the quote asset: <see cref="WallRules.Share" /> of the median value of the
    ///     visible book over the samples of the last hour, computed again once a minute; none until there are 60 samples.
    /// </summary>
    public decimal? Threshold => throw new NotImplementedException();

    /// <summary>
    ///     The walls that stand now, from the farthest ask to the farthest bid.
    /// </summary>
    public IReadOnlyList<Wall> Open => throw new NotImplementedException();

    private OrderBookWalls(Guid instrumentId, WallRules rules)
    {
        InstrumentId = instrumentId;
        Rules = rules;
    }

    /// <summary>
    ///     The walls of a contract whose book has given no sample yet.
    /// </summary>
    public static OrderBookWalls Create(Guid instrumentId, WallRules rules)
    {
        return new OrderBookWalls(instrumentId, rules);
    }

    /// <summary>
    ///     Takes the walls storage held open when the app started. They stay open until the first sample with a threshold, which they are
    ///     checked against as after a rebuild of the book; one found gone ended when it was saved the last time.
    /// </summary>
    public void Restore(IEnumerable<StoredWall> walls)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     The book was not collected for a while and is again: the open walls are checked against the next sample. A level that stood
    ///     the threshold until then starts again.
    /// </summary>
    public void Rebuilt()
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     Takes a sample of the collected book: the threshold, the walls that went on, ended or started, and the levels on their way to
    ///     become walls. Gives the levels that stood long enough but found their side full, at <see cref="WallRules.MaxPerSide" /> walls.
    /// </summary>
    public IReadOnlyList<Wall> Observe(OrderBook book, OrderBookSample sample)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     Takes a trade of the contract: one at the price of a wall, or of a level on its way to become one, with its taker against it
    ///     counts for it from its start on. Any other is let pass.
    /// </summary>
    public void Trade(decimal price, decimal size, bool takerIsBuyer, DateTimeOffset time)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     The walls storage should hold as they are now and does not: the ones that changed since their last save and stood
    ///     <see cref="WallRules.KeepDuration" /> by <paramref name="now" />, the ones that ended since.
    /// </summary>
    public IReadOnlyList<Wall> TakeToSave(DateTimeOffset now)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     Storage holds these walls now: the ones still as they were then are not saved again until they change.
    /// </summary>
    public void Saved(IEnumerable<Wall> walls)
    {
        throw new NotImplementedException();
    }
}