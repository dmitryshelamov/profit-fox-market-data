namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;

/// <summary>
///     A wall of <c>order_book_walls</c> as a read of the history gives it.
/// </summary>
internal sealed record WallDb
{
    public string Side { get; init; } = "";

    public decimal Price { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? EndedAt { get; init; }

    public string? End { get; init; }

    public decimal Placed { get; init; }

    public decimal Remaining { get; init; }

    public decimal Filled { get; init; }

    public int Fills { get; init; }

    public decimal Threshold { get; init; }
}