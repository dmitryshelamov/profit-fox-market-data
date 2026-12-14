using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the days of the instruments rebuilt from the archive of trades, or found without one.
/// </summary>
public interface ITradePriceArchiveRepository
{
    /// <summary>
    ///     The days of the instrument from <paramref name="from" /> on that were rebuilt from the archive or found without one.
    /// </summary>
    Task<IReadOnlySet<DateOnly>> GetMarkedDaysAsync(Guid instrumentId, DateOnly from, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks the day of the instrument as one the archive has no file of: it is not asked for again.
    /// </summary>
    Task MarkNoArchiveAsync(Guid instrumentId, DateOnly day, DateTimeOffset checkedAt, CancellationToken cancellationToken);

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