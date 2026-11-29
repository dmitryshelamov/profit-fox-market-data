using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the days of the trading of the shares of T-Invest that T-Invest told, each with its main session or none.
/// </summary>
public interface ITInvestTradingDayRepository
{
    /// <summary>
    ///     The stored days from <paramref name="from" /> to <paramref name="to" />, both included, by date.
    /// </summary>
    Task<IReadOnlyList<TInvestTradingDay>> GetAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds the days, read from T-Invest at <paramref name="readAt" />, or replaces the stored ones of the same date, all together; a
    ///     stored day they do not hold stays as it was.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<TInvestTradingDay> days, DateTimeOffset readAt, CancellationToken cancellationToken);
}