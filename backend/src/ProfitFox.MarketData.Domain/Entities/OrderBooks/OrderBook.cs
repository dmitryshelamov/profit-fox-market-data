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
    private static readonly IComparer<decimal> Descending = Comparer<decimal>.Create((left, right) => right.CompareTo(left));

    // Sorted arrays: a change moves at most a thousand levels, and a sample reads them in order without a tree to walk.
    private readonly SortedList<decimal, decimal> _bids = new SortedList<decimal, decimal>(Descending);

    private readonly SortedList<decimal, decimal> _asks = new SortedList<decimal, decimal>();

    // The samples in a row that found the book crossed.
    private int _crossedSamples;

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
    public IReadOnlyList<OrderBookLevel> Bids => Levels(_bids);

    /// <summary>
    ///     The sell orders, the best price first.
    /// </summary>
    public IReadOnlyList<OrderBookLevel> Asks => Levels(_asks);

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
        _bids.Clear();
        _asks.Clear();
        Apply(_bids, bids);
        Apply(_asks, asks);
        IsCollected = true;
        IsCrossed = false;
        _crossedSamples = 0;
    }

    /// <summary>
    ///     Applies a change of the book: a level of size zero is taken out, any other is put in or replaced. A change before the first
    ///     snapshot, or after the book was lost and before the next one, is not applied: the snapshot replaces the book anyway.
    /// </summary>
    public void Update(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        if (!IsCollected)
        {
            return;
        }

        Apply(_bids, bids);
        Apply(_asks, asks);
    }

    /// <summary>
    ///     The connection of the book broke: it is not collected until a new snapshot comes.
    /// </summary>
    public void Lose()
    {
        IsCollected = false;
    }

    /// <summary>
    ///     What the book shows at <paramref name="time" />; null when it is not collected, has a side empty or is crossed. The second
    ///     sample in a row that finds it crossed leaves it not collected and <see cref="IsCrossed" />.
    /// </summary>
    public OrderBookSample? Sample(DateTimeOffset time)
    {
        if (!IsCollected || _bids.Count == 0 || _asks.Count == 0)
        {
            return null;
        }

        decimal bid = _bids.Keys[0];
        decimal ask = _asks.Keys[0];

        if (bid >= ask)
        {
            _crossedSamples++;

            if (_crossedSamples >= 2)
            {
                IsCollected = false;
                IsCrossed = true;
            }

            return null;
        }

        _crossedSamples = 0;

        return new OrderBookSample(time, bid, ask, buySlippage: null, sellSlippage: null, bidReach: null, askReach: null, []);
    }

    private static void Apply(SortedList<decimal, decimal> side, IEnumerable<OrderBookLevel> levels)
    {
        foreach (OrderBookLevel level in levels)
        {
            if (level.Size == 0)
            {
                side.Remove(level.Price);
            }
            else
            {
                side[level.Price] = level.Size;
            }
        }
    }

    private static OrderBookLevel[] Levels(SortedList<decimal, decimal> side)
    {
        var levels = new OrderBookLevel[side.Count];

        for (var index = 0; index < levels.Length; index++)
        {
            levels[index] = new OrderBookLevel(side.Keys[index], side.Values[index]);
        }

        return levels;
    }
}