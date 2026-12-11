namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;

/// <summary>
///     A column of a table of the map as a read of it gives it.
/// </summary>
internal sealed record OrderBookMapColumnDb
{
    public DateTimeOffset Time { get; init; }

    public int Samples { get; init; }

    public int BidFrom { get; init; }

    public float[] Bids { get; init; } = [];

    public int AskFrom { get; init; }

    public float[] Asks { get; init; } = [];
}