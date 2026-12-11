using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     Where a read of the history of walls goes on: after the wall of this start, side and price, the walls ordered from the latest start
///     back. It goes over the API as an opaque text.
/// </summary>
public sealed record WallCursor
{
    public DateTimeOffset StartedAt { get; }

    public OrderBookSide Side { get; }

    public decimal Price { get; }

    public WallCursor(DateTimeOffset startedAt, OrderBookSide side, decimal price)
    {
        StartedAt = startedAt;
        Side = side;
        Price = price;
    }

    /// <summary>
    ///     The cursor a text of <see cref="ToString" /> tells; null when the text is not one.
    /// </summary>
    public static WallCursor? Parse(string text)
    {
        throw new NotImplementedException();
    }

    public override string ToString()
    {
        throw new NotImplementedException();
    }
}