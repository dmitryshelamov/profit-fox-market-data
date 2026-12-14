namespace ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

/// <summary>
///     The minutes of an instrument from <see cref="From" /> to <see cref="To" />, not included, whose trades were collected whole.
/// </summary>
public sealed record CoveredMinutes
{
    public Guid InstrumentId { get; }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public CoveredMinutes(Guid instrumentId, DateTimeOffset from, DateTimeOffset to)
    {
        InstrumentId = instrumentId;
        From = from;
        To = to;
    }

    public static IReadOnlyList<CoveredMinutes> Merge(IEnumerable<CoveredMinutes> ranges)
    {
        return [.. ranges];
    }
}