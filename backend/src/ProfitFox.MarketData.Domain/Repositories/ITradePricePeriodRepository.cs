using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Builds the rows by price of the hours and days of the instruments from the stored rows of their minutes and hours.
/// </summary>
public interface ITradePricePeriodRepository
{
    /// <summary>
    ///     Builds the rows of the <paramref name="period" /> that starts at <paramref name="time" /> for every instrument anew: an hour from
    ///     its minutes, a day from its hours, a row a price with their sums. What was built of it before is replaced whole, in one
    ///     transaction.
    /// </summary>
    Task BuildAsync(TradePricePeriod period, DateTimeOffset time, CancellationToken cancellationToken);
}