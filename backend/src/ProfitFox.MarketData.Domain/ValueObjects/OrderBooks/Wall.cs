using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     One level of an order book that stood as a wall, from <see cref="StartedAt" />, the first sample it was worth the threshold on, to
///     <see cref="EndedAt" />, none while it stands; sizes in the base asset. Bybit tells the book and the trades apart and not in order,
///     so what was filled is not tied to a change of the level: it is what the trades at the price of the wall against it add up to since
///     its start, no more than what left the level. The rest of what left it was cancelled. So the same trades and changes give the same
///     wall in whatever order they came. A trade can eat an order the book does not show, a retail one or a hidden part: then
///     <see cref="Filled" /> is too high, but never above what left the level.
/// </summary>
public sealed record Wall
{
    /// <summary>
    ///     The id of the instrument in the catalog the book is of.
    /// </summary>
    public Guid InstrumentId { get; }

    public OrderBookSide Side { get; }

    public decimal Price { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset? EndedAt { get; }

    public WallEnd? End { get; }

    /// <summary>
    ///     The size of the level at the start, and every growth of it since.
    /// </summary>
    public decimal Placed { get; }

    /// <summary>
    ///     The size of the level on the last sample it was seen on.
    /// </summary>
    public decimal Remaining { get; }

    /// <summary>
    ///     The sizes of the trades at the price of the wall against it since its start.
    /// </summary>
    public decimal Traded { get; }

    /// <summary>
    ///     How many trades <see cref="Traded" /> sums.
    /// </summary>
    public int Fills { get; }

    /// <summary>
    ///     The threshold of the book when the wall started, in the quote asset: the wall ends below half of it, whatever the threshold
    ///     of the book is later.
    /// </summary>
    public decimal Threshold { get; }

    /// <summary>
    ///     What the trades took of the wall: <see cref="Traded" />, no more than what left the level.
    /// </summary>
    public decimal Filled => Math.Min(Traded, Math.Max(Placed - Remaining, 0));

    /// <summary>
    ///     What left the level and the trades do not account for.
    /// </summary>
    public decimal Cancelled => Math.Max(Placed - Remaining, 0) - Filled;

    public Wall(
        Guid instrumentId,
        OrderBookSide side,
        decimal price,
        DateTimeOffset startedAt,
        DateTimeOffset? endedAt,
        WallEnd? end,
        decimal placed,
        decimal remaining,
        decimal traded,
        int fills,
        decimal threshold)
    {
        InstrumentId = instrumentId;
        Side = side;
        Price = price;
        StartedAt = startedAt;
        EndedAt = endedAt;
        End = end;
        Placed = placed;
        Remaining = remaining;
        Traded = traded;
        Fills = fills;
        Threshold = threshold;
    }

    /// <summary>
    ///     A wall that starts at <paramref name="time" /> with the level of <paramref name="size" />, at the threshold of the book then.
    /// </summary>
    public static Wall Start(Guid instrumentId, OrderBookSide side, decimal price, DateTimeOffset time, decimal size, decimal threshold)
    {
        return new Wall(instrumentId, side, price, time, endedAt: null, end: null, size, size, traded: 0, fills: 0, threshold);
    }

    /// <summary>
    ///     The wall with the size of its level on a sample: a growth adds to what was placed.
    /// </summary>
    public Wall Observe(decimal size)
    {
        return size == Remaining
            ? this
            : new Wall(InstrumentId, Side, Price, StartedAt, EndedAt, End, Placed + Math.Max(size - Remaining, 0), size, Traded, Fills, Threshold);
    }

    /// <summary>
    ///     The wall with one more trade against it.
    /// </summary>
    public Wall Trade(decimal size)
    {
        return new Wall(InstrumentId, Side, Price, StartedAt, EndedAt, End, Placed, Remaining, Traded + size, Fills + 1, Threshold);
    }

    /// <summary>
    ///     The wall ended at <paramref name="time" /> as its level went: filled when the trades took at least as much as was cancelled.
    /// </summary>
    public Wall Close(DateTimeOffset time)
    {
        return Close(Filled >= Cancelled ? WallEnd.Filled : WallEnd.Cancelled, time);
    }

    /// <summary>
    ///     The wall ended at <paramref name="time" /> for another reason: out of view or lost.
    /// </summary>
    public Wall Close(WallEnd end, DateTimeOffset time)
    {
        return new Wall(InstrumentId, Side, Price, StartedAt, time, end, Placed, Remaining, Traded, Fills, Threshold);
    }
}