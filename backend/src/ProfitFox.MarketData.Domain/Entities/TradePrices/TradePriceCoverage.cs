using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     Which minutes of the collected instruments are collected whole: a minute is, when the trades of its instrument were heard from its
///     start until it was closed, with no break. An instrument is watched from the first whole minute after it is heard from, and not at
///     all once it is lost. Not safe from several threads at once.
/// </summary>
public sealed class TradePriceCoverage : AggregateRoot
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    // The first minute of each watched instrument collected whole.
    private readonly Dictionary<Guid, DateTimeOffset> _watchedFrom = [];

    // The minutes before this one were closed.
    private DateTimeOffset _closedBefore;

    private TradePriceCoverage(DateTimeOffset closedBefore)
    {
        _closedBefore = closedBefore;
    }

    /// <summary>
    ///     No instrument watched yet; the minutes before <paramref name="closedBefore" /> are closed.
    /// </summary>
    public static TradePriceCoverage Create(DateTimeOffset closedBefore)
    {
        return new TradePriceCoverage(closedBefore);
    }

    /// <summary>
    ///     The trades of the instrument are heard and counted from <paramref name="since" /> on: the minutes from the first one that starts
    ///     at or after it are collected whole while it is not lost.
    /// </summary>
    public void Watch(Guid instrumentId, DateTimeOffset since)
    {
        DateTimeOffset start = MinuteRange.StartOfMinute(since);
        _watchedFrom[instrumentId] = start == since ? start : start + Minute;
    }

    /// <summary>
    ///     The trades of the instrument are not heard or not counted from now on: no minute not closed yet is collected whole.
    /// </summary>
    public void Lose(Guid instrumentId)
    {
        _watchedFrom.Remove(instrumentId);
    }

    /// <summary>
    ///     Closes the minutes before <paramref name="closedBefore" /> and gives the ones of them collected whole, a range an instrument.
    /// </summary>
    public IReadOnlyList<CoveredMinutes> Close(DateTimeOffset closedBefore)
    {
        var covered = new List<CoveredMinutes>();

        foreach ((Guid instrumentId, DateTimeOffset watchedFrom) in _watchedFrom)
        {
            DateTimeOffset from = watchedFrom > _closedBefore ? watchedFrom : _closedBefore;

            if (from < closedBefore)
            {
                covered.Add(new CoveredMinutes(instrumentId, from, closedBefore));
            }
        }

        if (closedBefore > _closedBefore)
        {
            _closedBefore = closedBefore;
        }

        return covered;
    }
}