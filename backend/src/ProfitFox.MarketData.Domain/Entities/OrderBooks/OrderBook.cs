using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The order book of a contract as its stream builds it: a snapshot of every level up to <see cref="Depth" /> a side, and the changes
///     that follow it. The book is collected from its snapshot on, while its connection lives; a book not collected gives no sample. How
///     long nothing changed does not matter: the book of a quiet contract stays collected. A change lost without a break of the
///     connection leaves its trace as a crossed book, whose best bid is not below its best ask; a book crossed on two samples in a row is
///     not collected until a new snapshot comes. The book is not stored.
/// </summary>
public sealed class OrderBook : AggregateRoot
{
    /// <summary>
    ///     The levels a side of the subscription gives at most.
    /// </summary>
    public int Depth { get; }

    /// <summary>
    ///     Built from a snapshot, with no break of the connection or crossing since.
    /// </summary>
    public bool IsCollected { get; private set; }

    /// <summary>
    ///     Crossed on two samples in a row since the last snapshot: the book needs a new one.
    /// </summary>
    public bool IsCrossed { get; private set; }

    /// <summary>
    ///     The buy orders, the best price first.
    /// </summary>
    public IReadOnlyList<OrderBookLevel> Bids => throw new NotImplementedException();

    /// <summary>
    ///     The sell orders, the best price first.
    /// </summary>
    public IReadOnlyList<OrderBookLevel> Asks => throw new NotImplementedException();

    private OrderBook(int depth)
    {
        Depth = depth;
    }

    /// <summary>
    ///     The book of a contract whose snapshot has not come yet.
    /// </summary>
    public static OrderBook Create(int depth)
    {
        return new OrderBook(depth);
    }

    /// <summary>
    ///     Replaces the whole book with the snapshot: the book is collected from now on.
    /// </summary>
    public void Snapshot(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     Applies a change of the book: a level of size zero is taken out, any other is put in or replaced. A change before the first
    ///     snapshot, or after the book was lost and before the next one, is not applied: the snapshot replaces the book anyway.
    /// </summary>
    public void Update(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     The connection of the book broke: it is not collected until a new snapshot comes.
    /// </summary>
    public void Lose()
    {
        throw new NotImplementedException();
    }

    /// <summary>
    ///     What the book shows at <paramref name="time" />; null when it is not collected, has a side empty or is crossed. The second
    ///     sample in a row that finds it crossed leaves it not collected and <see cref="IsCrossed" />.
    /// </summary>
    public OrderBookSample? Sample(DateTimeOffset time)
    {
        throw new NotImplementedException();
    }
}