using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The walls of the order book of one contract, found on the samples of its collected book and the trades at their prices. A wall is
///     one level, never a cluster of them: a level becomes one once it is worth <see cref="Threshold" /> on every sample for
///     <see cref="WallRules.MinDuration" />, from the first of those samples on, and ends on the sample where it is worth less than half
///     the threshold or is gone, as filled or cancelled, or where its price left a side not visible whole, as out of view. An ended wall
///     never opens again: the same level makes a new one. While the book is not collected the walls stay as they are; the first sample
///     after it is again goes on with the ones whose level is still worth half the threshold, and ends the others as lost. Nothing of
///     this is stored here: what storage should hold is taken with <see cref="TakeToSave" />.
/// </summary>
public sealed class OrderBookWalls : AggregateRoot
{
    // The samples the threshold is the median of, and how often it is computed again.
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private const int MinSamples = 60;

    // The value of the visible book on each sample of the last hour, oldest first.
    private readonly Queue<(DateTimeOffset Time, decimal Turnover)> _turnovers = new Queue<(DateTimeOffset, decimal)>();

    // The walls that stand and the levels on their way to become walls, by side and price.
    private readonly Dictionary<(OrderBookSide Side, decimal Price), Wall> _walls = [];

    private readonly Dictionary<(OrderBookSide Side, decimal Price), Wall> _candidates = [];

    // The walls restored from storage that no sample was checked against yet, with when each was saved the last time.
    private readonly Dictionary<(OrderBookSide Side, decimal Price), DateTimeOffset> _restored = [];

    // The walls that stand and changed since storage held them, and the ones that ended and storage does not hold yet.
    private readonly HashSet<(OrderBookSide Side, decimal Price)> _changed = [];

    private readonly List<Wall> _ended = [];

    private DateTimeOffset? _computedAt;

    // The book was rebuilt, or the walls were restored: the next sample with a threshold checks them.
    private bool _toCheck;

    public Guid InstrumentId { get; }

    public WallRules Rules { get; }

    /// <summary>
    ///     What a level must be worth to become a wall, in the quote asset: <see cref="WallRules.Share" /> of the median value of the
    ///     visible book over the samples of the last hour, computed again once a minute; none until there are 60 samples.
    /// </summary>
    public decimal? Threshold { get; private set; }

    /// <summary>
    ///     The walls that stand now, from the farthest ask to the farthest bid.
    /// </summary>
    public IReadOnlyList<Wall> Open => [.. _walls.Values.OrderByDescending(wall => wall.Price)];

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
        foreach (StoredWall stored in walls)
        {
            (OrderBookSide, decimal) key = (stored.Wall.Side, stored.Wall.Price);
            _walls[key] = stored.Wall;
            _restored[key] = stored.SavedAt;
        }

        _toCheck = true;
    }

    /// <summary>
    ///     The book was not collected for a while and is again: the open walls are checked against the next sample. A level on its way
    ///     to become a wall starts again.
    /// </summary>
    public void Rebuilt()
    {
        _candidates.Clear();
        _toCheck = true;
    }

    /// <summary>
    ///     Takes a sample of the collected book: the threshold, the walls that went on, ended or started, and the levels on their way to
    ///     become walls. Gives the levels that stood long enough but found their side full, at <see cref="WallRules.MaxPerSide" /> walls.
    /// </summary>
    public IReadOnlyList<Wall> Observe(OrderBook book, OrderBookSample sample)
    {
        Measure(sample);

        if (Threshold is not { } threshold)
        {
            return [];
        }

        if (_toCheck)
        {
            Check(book, sample, threshold);
            _toCheck = false;
        }
        else
        {
            Follow(book, sample, threshold);
        }

        return Watch(book, sample, threshold);
    }

    /// <summary>
    ///     Takes a trade of the contract: one at the price of a wall, or of a level on its way to become one, with its taker against it
    ///     counts for it from its start on. Any other is let pass.
    /// </summary>
    public void Trade(decimal price, decimal size, bool takerIsBuyer, DateTimeOffset time)
    {
        // A buyer takes the sell orders, a seller the buy ones.
        (OrderBookSide, decimal) key = (takerIsBuyer ? OrderBookSide.Ask : OrderBookSide.Bid, price);

        if (_walls.TryGetValue(key, out Wall? wall) && time >= wall.StartedAt)
        {
            _walls[key] = wall.Trade(size);
            _changed.Add(key);
        }
        else if (_candidates.TryGetValue(key, out Wall? candidate) && time >= candidate.StartedAt)
        {
            _candidates[key] = candidate.Trade(size);
        }
    }

    /// <summary>
    ///     The walls storage should hold as they are now and does not: the ones that changed since their last save and stood
    ///     <see cref="WallRules.KeepDuration" /> by <paramref name="now" />, the ones that ended since.
    /// </summary>
    public IReadOnlyList<Wall> TakeToSave(DateTimeOffset now)
    {
        return
        [
            .. _changed.Select(key => _walls[key]).Where(wall => now - wall.StartedAt >= Rules.KeepDuration),
            .. _ended
        ];
    }

    /// <summary>
    ///     Storage holds these walls now: the ones still as they were then are not saved again until they change.
    /// </summary>
    public void Saved(IEnumerable<Wall> walls)
    {
        foreach (Wall wall in walls)
        {
            (OrderBookSide, decimal) key = (wall.Side, wall.Price);

            if (wall.EndedAt is not null)
            {
                _ended.Remove(wall);
            }
            else if (_walls.TryGetValue(key, out Wall? now) && now == wall)
            {
                _changed.Remove(key);
            }
        }
    }

    // The value of the book joins the hour, and the threshold is computed again once a minute: the first time as soon as the hour holds
    // 60 samples.
    private void Measure(OrderBookSample sample)
    {
        _turnovers.Enqueue((sample.Time, sample.Turnover));

        while (_turnovers.Peek().Time <= sample.Time - Hour)
        {
            _turnovers.Dequeue();
        }

        if (_turnovers.Count < MinSamples || sample.Time - _computedAt < Minute)
        {
            return;
        }

        decimal[] turnovers = [.. _turnovers.Select(turnover => turnover.Turnover).Order()];
        int middle = turnovers.Length / 2;
        decimal median = turnovers.Length % 2 == 1 ? turnovers[middle] : (turnovers[middle - 1] + turnovers[middle]) / 2;
        Threshold = Rules.Share * median;
        _computedAt = sample.Time;
    }

    // The first sample after a rebuild or a restart: a wall whose level is still worth half the threshold goes on, any other ended as
    // lost, at this sample, or at its last save for one restored from storage.
    private void Check(OrderBook book, OrderBookSample sample, decimal threshold)
    {
        foreach (((OrderBookSide side, decimal price) key, Wall wall) in _walls.ToArray())
        {
            decimal size = book.SizeAt(key.side, key.price);

            if (book.Shows(key.side, key.price) && size * key.price >= threshold / 2)
            {
                Change(key, wall.Observe(size));
            }
            else
            {
                End(key, wall.Close(WallEnd.Lost, _restored.GetValueOrDefault(key, sample.Time)));
            }
        }

        _restored.Clear();
    }

    // Every wall on a sample of the book it follows: out of view past the edge of a side not visible whole, ended below half the
    // threshold, else the size of its level now.
    private void Follow(OrderBook book, OrderBookSample sample, decimal threshold)
    {
        foreach (((OrderBookSide side, decimal price) key, Wall wall) in _walls.ToArray())
        {
            if (!book.Shows(key.side, key.price))
            {
                End(key, wall.Close(WallEnd.OutOfView, sample.Time));

                continue;
            }

            decimal size = book.SizeAt(key.side, key.price);
            Wall seen = wall.Observe(size);

            if (size * key.price < threshold / 2)
            {
                End(key, seen.Close(sample.Time));
            }
            else
            {
                Change(key, seen);
            }
        }
    }

    // The levels worth the threshold that are no wall yet: a new one starts on its way, one that dropped below the threshold is
    // forgotten, and one that stood long enough becomes a wall while its side has room.
    private List<Wall> Watch(OrderBook book, OrderBookSample sample, decimal threshold)
    {
        var refused = new List<Wall>();
        var seen = new HashSet<(OrderBookSide, decimal)>();

        foreach (OrderBookSide side in Enum.GetValues<OrderBookSide>())
        {
            int open = _walls.Keys.Count(key => key.Side == side);

            foreach (OrderBookLevel level in book.LevelsWorth(side, threshold))
            {
                (OrderBookSide, decimal) key = (side, level.Price);

                if (_walls.ContainsKey(key))
                {
                    continue;
                }

                seen.Add(key);
                Wall candidate = _candidates.TryGetValue(key, out Wall? watched)
                    ? watched.Observe(level.Size)
                    : Wall.Start(InstrumentId, side, level.Price, sample.Time, level.Size);

                if (sample.Time - candidate.StartedAt < Rules.MinDuration)
                {
                    _candidates[key] = candidate;
                }
                else if (open < Rules.MaxPerSide)
                {
                    _candidates.Remove(key);
                    Change(key, candidate);
                    open++;
                }
                else
                {
                    _candidates.Remove(key);
                    seen.Remove(key);
                    refused.Add(candidate);
                }
            }
        }

        foreach ((OrderBookSide, decimal) key in _candidates.Keys.Where(key => !seen.Contains(key)).ToArray())
        {
            _candidates.Remove(key);
        }

        return refused;
    }

    private void Change((OrderBookSide, decimal) key, Wall wall)
    {
        if (!_walls.TryGetValue(key, out Wall? was) || was != wall)
        {
            _walls[key] = wall;
            _changed.Add(key);
        }
    }

    // A wall that ended goes to storage if it stood long enough to be kept, or is there already as one restored from it.
    private void End((OrderBookSide, decimal) key, Wall wall)
    {
        _walls.Remove(key);
        _changed.Remove(key);

        if (wall.EndedAt - wall.StartedAt >= Rules.KeepDuration || _restored.ContainsKey(key))
        {
            _ended.Add(wall);
        }
    }
}