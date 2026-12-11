using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Entities.OrderBooks;

/// <summary>
///     The walls of the order book of one contract, found on the samples of its collected book and the trades at their prices. A wall is
///     one level, never a cluster of them: a level becomes one once it is worth <see cref="Threshold" /> on every sample for
///     <see cref="WallRules.MinDuration" />, from the first of those samples on, and ends on the sample where it is worth less than half
///     its own threshold, the one of its start, or is gone, as filled or cancelled, or where its price left a side not visible whole, as
///     out of view. An ended wall never opens again: the same level makes a new one. While the book is not collected the walls stay as
///     they are; the first sample after it is again goes on with the ones whose level is still worth half their threshold, and ends the
///     others as lost. The walls stand by their own thresholds, so they are followed while the book has none. The book and
///     the trades come apart, so a trade of before the end of a wall that comes after it still counts for <see cref="LateTrades" />, and
///     only then is the end of the wall settled, filled or cancelled. Nothing of this is stored here: what storage should hold is taken
///     with <see cref="TakeToSave" />.
/// </summary>
public sealed class OrderBookWalls : AggregateRoot
{
    /// <summary>
    ///     How long after its end a wall still takes the trades of before it.
    /// </summary>
    public static readonly TimeSpan LateTrades = TimeSpan.FromSeconds(5);

    // The seconds of the hour the threshold is the median of, at most a sample each, and how often it is computed again.
    private const int HourSeconds = 3600;

    private const int MinSamples = 60;

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    // The median is sorted in a buffer of the thread, so a pass over the market allocates none.
    [ThreadStatic]
    private static double[]? Sorted;

    // The value of the visible book on the sample of each second of the last hour, by the second modulo the hour, and the second each
    // value is of, counted from just before the first sample; zero where no sample of the hour is.
    private readonly double[] _turnovers = new double[HourSeconds];

    private readonly int[] _seconds = new int[HourSeconds];

    // The walls that ended a moment ago, by side and price, with whether their level went: a trade of before their end may still come.
    private readonly Dictionary<(OrderBookSide Side, decimal Price), (Wall Wall, bool ByLevel)> _closing = [];

    // The walls that stand and the levels on their way to become walls, by side and price.
    private readonly Dictionary<(OrderBookSide Side, decimal Price), Wall> _walls = [];

    private readonly Dictionary<(OrderBookSide Side, decimal Price), Wall> _candidates = [];

    // The walls restored from storage that no sample was checked against yet, with when each was saved the last time.
    private readonly Dictionary<(OrderBookSide Side, decimal Price), DateTimeOffset> _restored = [];

    // The walls that stand and changed since storage held them, and the ones that ended and storage does not hold yet.
    private readonly HashSet<(OrderBookSide Side, decimal Price)> _changed = [];

    private readonly List<Wall> _ended = [];

    // The second just before the first sample, the second of the last one, and how many samples the hour holds.
    private long? _epoch;

    private long _lastSecond;

    private int _samples;

    // When the threshold is computed again: a minute after the last time, the first time sooner by a part of the minute of the
    // contract's own, so the contracts that started together do not compute it in the same pass.
    private DateTimeOffset? _computeAt;

    // The book was rebuilt, or the walls were restored: the next sample checks them.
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
    ///     Takes the walls storage held open when the app started. They stay open until the first sample, which they are checked against
    ///     with their own thresholds as after a rebuild of the book; one found gone ended when it was saved the last time.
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
    ///     The book is collected no more for good, as its contract left the catalog: every wall that stands ends as lost at
    ///     <paramref name="time" />, and the levels on their way to become walls are forgotten.
    /// </summary>
    public void Lose(DateTimeOffset time)
    {
        foreach (((OrderBookSide side, decimal price) key, Wall wall) in _walls.ToArray())
        {
            End(key, wall.Close(WallEnd.Lost, _restored.GetValueOrDefault(key, time)), byLevel: false);
        }

        _restored.Clear();
        _candidates.Clear();
    }

    /// <summary>
    ///     Takes a sample of the collected book: the threshold, the walls that went on, ended or started, and the levels on their way to
    ///     become walls. Gives the levels that stood long enough but found their side full, at <see cref="WallRules.MaxPerSide" /> walls.
    /// </summary>
    public IReadOnlyList<Wall> Observe(OrderBook book, OrderBookSample sample)
    {
        Settle(sample.Time);
        Measure(sample);

        if (_toCheck)
        {
            Check(book, sample);
            _toCheck = false;
        }
        else
        {
            Follow(book, sample);
        }

        // A new wall needs a threshold of the book now: without one, no level is on its way to become one.
        if (Threshold is not { } threshold)
        {
            _candidates.Clear();

            return [];
        }

        return Watch(book, sample, threshold);
    }

    /// <summary>
    ///     Takes a trade of the contract: one at the price of a wall, or of a level on its way to become one, with its taker against it
    ///     counts for it from its start on, and for a wall that ended up to <see cref="LateTrades" /> ago, up to its end. Any other is let
    ///     pass.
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
        else if (_closing.TryGetValue(key, out (Wall Wall, bool ByLevel) closing) && time >= closing.Wall.StartedAt && time <= closing.Wall.EndedAt)
        {
            _closing[key] = (closing.Wall.Trade(size), closing.ByLevel);
        }
        else if (_candidates.TryGetValue(key, out Wall? candidate) && time >= candidate.StartedAt)
        {
            _candidates[key] = candidate.Trade(size);
        }
    }

    /// <summary>
    ///     The walls storage should hold as they are now and does not: the ones that changed since their last save and stood
    ///     <see cref="WallRules.KeepDuration" /> by <paramref name="now" />, the ones that ended since and were settled by then.
    /// </summary>
    public IReadOnlyList<Wall> TakeToSave(DateTimeOffset now)
    {
        Settle(now);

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

    // The value of the book joins the hour, the samples that left it are forgotten, and the threshold is computed again once a minute:
    // the first time as soon as the hour holds 60 samples. An hour of fewer has none.
    private void Measure(OrderBookSample sample)
    {
        long second = sample.Time.ToUnixTimeSeconds();
        _epoch ??= second - 1;

        if (second <= _lastSecond)
        {
            return;
        }

        // The seconds that left the hour since the last sample: all of them when it was an hour or more ago.
        if (second - _lastSecond >= HourSeconds)
        {
            Array.Clear(_seconds);
            _samples = 0;
        }
        else
        {
            for (long gone = _lastSecond - HourSeconds + 1; gone <= second - HourSeconds; gone++)
            {
                var slot = (int)(gone % HourSeconds);

                // An empty slot holds 0, which a second gone before the first sample would match.
                if (_seconds[slot] != 0 && _seconds[slot] == gone - _epoch)
                {
                    _seconds[slot] = 0;
                    _samples--;
                }
            }
        }

        var at = (int)(second % HourSeconds);
        _seconds[at] = (int)(second - _epoch.Value);
        _turnovers[at] = (double)sample.Turnover;
        _samples++;
        _lastSecond = second;

        if (_samples < MinSamples)
        {
            Threshold = null;
            _computeAt = null;

            return;
        }

        if (Threshold is not null && sample.Time < _computeAt)
        {
            return;
        }

        _computeAt = Threshold is null ? sample.Time.AddSeconds(1 + (uint)InstrumentId.GetHashCode() % 60) : sample.Time + Minute;
        Threshold = Rules.Share * (decimal)Median();
    }

    private double Median()
    {
        double[] sorted = Sorted ??= new double[HourSeconds];
        var count = 0;

        for (var slot = 0; slot < HourSeconds; slot++)
        {
            if (_seconds[slot] != 0)
            {
                sorted[count++] = _turnovers[slot];
            }
        }

        Array.Sort(sorted, index: 0, count);
        int middle = count / 2;

        return count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // The first sample after a rebuild or a restart: a wall whose level is still worth half its threshold goes on, any other ended as
    // lost, at this sample, or at its last save for one restored from storage.
    private void Check(OrderBook book, OrderBookSample sample)
    {
        foreach (((OrderBookSide side, decimal price) key, Wall wall) in _walls.ToArray())
        {
            decimal size = book.SizeAt(key.side, key.price);

            if (book.Shows(key.side, key.price) && size * key.price >= wall.Threshold / 2)
            {
                Change(key, wall.Observe(size));
            }
            else
            {
                End(key, wall.Close(WallEnd.Lost, _restored.GetValueOrDefault(key, sample.Time)), byLevel: false);
            }
        }

        _restored.Clear();
    }

    // Every wall on a sample of the book it follows: out of view past the edge of a side not visible whole, ended below half its
    // threshold, else the size of its level now.
    private void Follow(OrderBook book, OrderBookSample sample)
    {
        foreach (((OrderBookSide side, decimal price) key, Wall wall) in _walls.ToArray())
        {
            if (!book.Shows(key.side, key.price))
            {
                End(key, wall.Close(WallEnd.OutOfView, sample.Time), byLevel: false);

                continue;
            }

            decimal size = book.SizeAt(key.side, key.price);
            Wall seen = wall.Observe(size);

            if (size * key.price < wall.Threshold / 2)
            {
                End(key, seen.Close(sample.Time), byLevel: true);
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
                    : Wall.Start(InstrumentId, side, level.Price, sample.Time, level.Size, threshold);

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

    // A wall that ended goes to storage if it stood long enough to be kept, or is there already as one restored from it: a lost one at
    // once, any other once the trades of before its end had their time to come.
    private void End((OrderBookSide, decimal) key, Wall wall, bool byLevel)
    {
        _walls.Remove(key);
        _changed.Remove(key);

        if (wall.EndedAt - wall.StartedAt < Rules.KeepDuration && !_restored.ContainsKey(key))
        {
            return;
        }

        if (wall.End == WallEnd.Lost)
        {
            _ended.Add(wall);
        }
        else
        {
            // One wall a price waits for its late trades: one that still waits is settled with the trades it had.
            if (_closing.Remove(key, out (Wall Wall, bool ByLevel) waiting))
            {
                _ended.Add(waiting.ByLevel ? waiting.Wall.Close(waiting.Wall.EndedAt!.Value) : waiting.Wall);
            }

            _closing[key] = (wall, byLevel);
        }
    }

    // The walls whose late trades had their time by now are settled: a wall whose level went ends filled or cancelled by what the trades
    // took.
    private void Settle(DateTimeOffset now)
    {
        if (_closing.Count == 0)
        {
            return;
        }

        foreach (((OrderBookSide, decimal) key, (Wall wall, bool byLevel)) in _closing.Where(closing => now - closing.Value.Wall.EndedAt >= LateTrades).ToArray())
        {
            _closing.Remove(key);
            _ended.Add(byLevel ? wall.Close(wall.EndedAt!.Value) : wall);
        }
    }
}