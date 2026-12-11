namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Contracts;

/// <summary>
///     An open wall of <c>order_book_walls</c> as the start of the collection reads it.
/// </summary>
internal sealed record StoredWallDb
{
    public Guid InstrumentId { get; init; }

    public string Side { get; init; } = "";

    public decimal Price { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public decimal Placed { get; init; }

    public decimal Remaining { get; init; }

    public decimal Filled { get; init; }

    public int Fills { get; init; }

    public decimal Threshold { get; init; }

    public DateTimeOffset SavedAt { get; init; }
}