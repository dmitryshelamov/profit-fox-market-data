using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the days of the instruments rebuilt from the archive of trades, or found without one.
/// </summary>
public interface ITradePriceArchiveRepository
{
    /// <summary>
    ///     The days of the instrument from <paramref name="from" /> on that were rebuilt from the archive or found without one, and those
    ///     whose file could not be read when they were checked at <paramref name="unreadableSince" /> or later.
    /// </summary>
    Task<IReadOnlySet<DateOnly>> GetMarkedDaysAsync(Guid instrumentId, DateOnly from, DateTimeOffset unreadableSince, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks the day of the instrument as one the archive has no file of, which is not asked for again, or as one whose file could not
    ///     be read; a mark the day had is replaced.
    /// </summary>
    Task MarkAsync(Guid instrumentId, DateOnly day, ArchiveDayState state, DateTimeOffset checkedAt, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces the day of the instrument with what its archive gave, in one transaction: its minutes and large orders, its hours
    ///     and itself built anew from them, its whole day covered, and the day marked as rebuilt.
    /// </summary>
    Task ReplaceDayAsync(
        Guid instrumentId,
        DateOnly day,
        IReadOnlyCollection<TradePriceMinute> minutes,
        IReadOnlyCollection<LargeTrade> trades,
        DateTimeOffset checkedAt,
        CancellationToken cancellationToken);
}