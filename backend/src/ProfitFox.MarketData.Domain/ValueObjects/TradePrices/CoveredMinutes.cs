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

    /// <summary>
    ///     The ranges with the ones of an instrument that touch or overlap one another made one, by instrument and start.
    /// </summary>
    public static IReadOnlyList<CoveredMinutes> Merge(IEnumerable<CoveredMinutes> ranges)
    {
        var merged = new List<CoveredMinutes>();

        foreach (IGrouping<Guid, CoveredMinutes> instrument in ranges.GroupBy(range => range.InstrumentId))
        {
            CoveredMinutes? current = null;

            foreach (CoveredMinutes range in instrument.OrderBy(range => range.From))
            {
                if (current is not null && range.From <= current.To)
                {
                    current = new CoveredMinutes(current.InstrumentId, current.From, range.To > current.To ? range.To : current.To);

                    continue;
                }

                if (current is not null)
                {
                    merged.Add(current);
                }

                current = range;
            }

            merged.Add(current!);
        }

        return merged;
    }
}