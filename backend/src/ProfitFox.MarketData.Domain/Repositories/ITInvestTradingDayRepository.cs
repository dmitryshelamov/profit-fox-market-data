using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the days of the trading of the shares of T-Invest that T-Invest told, each with its main session or none, by the venue whose
///     schedule told them: the days of one venue never stand for the days of another.
/// </summary>
public interface ITInvestTradingDayRepository
{
    /// <summary>
    ///     The stored days of <paramref name="venue" /> from <paramref name="from" /> to <paramref name="to" />, both included, by date.
    /// </summary>
    Task<IReadOnlyList<TInvestTradingDay>> GetAsync(string venue, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    ///     The stored days of every venue from <paramref name="from" /> to <paramref name="to" />, both included, by date, one a date: the day
    ///     of the venue that told it last, the first by name of those read at the same moment. A venue with no main session stored on any day
    ///     is left out: it may tell its sessions by intervals of other types, and its days without one would stand for days without trading.
    /// </summary>
    Task<IReadOnlyList<TInvestVenueTradingDay>> GetOfEveryVenueAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    ///     The venue whose days were saved last, the first by name of those saved at the same moment; null when no day is stored.
    /// </summary>
    Task<string?> GetLastReadVenueAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Adds the days of <paramref name="venue" />, read from T-Invest at <paramref name="readAt" />, or replaces its stored ones of the same
    ///     date, all together; a stored day they do not hold, and every day of another venue, stays as it was.
    /// </summary>
    Task SaveAsync(string venue, IReadOnlyCollection<TInvestTradingDay> days, DateTimeOffset readAt, CancellationToken cancellationToken);
}