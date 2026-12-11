using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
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
        decimal mid = (bid + ask) / 2;
        Side bids = Measure(_bids, mid);
        Side asks = Measure(_asks, mid);
        var bands = new OrderBookBand[OrderBookSample.BandPercents.Count];

        for (var band = 0; band < bands.Length; band++)
        {
            bands[band] = new OrderBookBand(OrderBookSample.BandPercents[band], bids.Depths[band], asks.Depths[band]);
        }

        return new OrderBookSample(
            time,
            bid,
            ask,
            asks.AveragePrice / mid - 1,
            1 - bids.AveragePrice / mid,
            bids.Reach,
            asks.Reach,
            bands,
            bids.Turnover + asks.Turnover);
    }

    /// <summary>
    ///     The size of the level of <paramref name="price" /> on the side; zero when there is none.
    /// </summary>
    public decimal SizeAt(OrderBookSide side, decimal price)
    {
        return Of(side).GetValueOrDefault(price);
    }

    /// <summary>
    ///     Whether the book shows the price on the side: a side that holds as many levels as the subscription gives does not show what is
    ///     beyond its last level.
    /// </summary>
    public bool Shows(OrderBookSide side, decimal price)
    {
        SortedList<decimal, decimal> levels = Of(side);

        return levels.Count < Depth || levels.Comparer.Compare(price, levels.GetKeyAtIndex(levels.Count - 1)) <= 0;
    }

    /// <summary>
    ///     The levels of the side worth at least <paramref name="turnover" />, price times size, the best first.
    /// </summary>
    public IEnumerable<OrderBookLevel> LevelsWorth(OrderBookSide side, decimal turnover)
    {
        SortedList<decimal, decimal> levels = Of(side);

        for (var index = 0; index < levels.Count; index++)
        {
            decimal price = levels.GetKeyAtIndex(index);
            decimal size = levels.GetValueAtIndex(index);

            if (price * size >= turnover)
            {
                yield return new OrderBookLevel(price, size);
            }
        }
    }

    /// <summary>
    ///     Gives <paramref name="visit" /> the price and size of every level of the side no farther than <paramref name="share" /> of
    ///     <paramref name="mid" /> from it, the best first.
    /// </summary>
    public void VisitNear(OrderBookSide side, decimal mid, decimal share, Action<decimal, decimal> visit)
    {
        SortedList<decimal, decimal> levels = Of(side);

        // The levels go away from the mid, so the walk ends at the first one past the edge on its side.
        decimal edge = side == OrderBookSide.Bid ? mid - mid * share : mid + mid * share;
        int beyond = side == OrderBookSide.Bid ? -1 : 1;

        for (var index = 0; index < levels.Count; index++)
        {
            decimal price = levels.GetKeyAtIndex(index);

            if (price.CompareTo(edge) == beyond)
            {
                return;
            }

            visit(price, levels.GetValueAtIndex(index));
        }
    }

    private SortedList<decimal, decimal> Of(OrderBookSide side)
    {
        return side == OrderBookSide.Bid ? _bids : _asks;
    }

    // One walk over a side from its best level out: the depths of the bands, which nest, the average price of a market order of the
    // slippage amount, the reach when the side is not visible whole and what the whole side is worth.
    private Side Measure(SortedList<decimal, decimal> side, decimal mid)
    {
        int count = side.Count;
        decimal? reach = count >= Depth ? Math.Abs(side.GetKeyAtIndex(count - 1) - mid) / mid : null;
        IReadOnlyList<decimal> percents = OrderBookSample.BandPercents;
        var depths = new decimal?[percents.Count];
        decimal limit = mid * percents[0] / 100;
        var band = 0;
        var sum = 0m;
        decimal left = OrderBookSample.SlippageAmount;
        var bought = 0m;

        for (var index = 0; index < count; index++)
        {
            decimal price = side.GetKeyAtIndex(index);
            decimal size = side.GetValueAtIndex(index);

            while (band < depths.Length && Math.Abs(price - mid) > limit)
            {
                depths[band] = sum;

                if (++band < depths.Length)
                {
                    limit = mid * percents[band] / 100;
                }
            }

            decimal worth = price * size;
            sum += worth;

            if (left > 0)
            {
                decimal taken = Math.Min(worth, left);
                bought += taken / price;
                left -= taken;
            }
        }

        for (; band < depths.Length; band++)
        {
            depths[band] = sum;
        }

        // A band wider than the reach of a side not visible whole would sum only the part it shows.
        for (band = 0; band < depths.Length; band++)
        {
            if (reach is { } edge && percents[band] / 100 > edge)
            {
                depths[band] = null;
            }
        }

        return new Side(depths, left == 0 ? OrderBookSample.SlippageAmount / bought : null, reach, sum);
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

    private readonly record struct Side(decimal?[] Depths, decimal? AveragePrice, decimal? Reach, decimal Turnover);
}