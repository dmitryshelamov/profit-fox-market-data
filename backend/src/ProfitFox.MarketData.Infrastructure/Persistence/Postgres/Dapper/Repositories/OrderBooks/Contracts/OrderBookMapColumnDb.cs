namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Contracts;

/// <summary>
///     A column of <c>order_book_map_5m</c> as the building of the longer columns reads it.
/// </summary>
internal sealed record OrderBookMapColumnDb
{
    public Guid InstrumentId { get; init; }

    public DateTimeOffset Time { get; init; }

    public int Samples { get; init; }

    public int BidFrom { get; init; }

    public float[] Bids { get; init; } = [];

    public int AskFrom { get; init; }

    public float[] Asks { get; init; } = [];
}