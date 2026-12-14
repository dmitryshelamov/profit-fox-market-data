using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the minutes by price of the instruments.
/// </summary>
public interface ITradePriceMinuteRepository
{
    /// <summary>
    ///     Stores the rows of the minutes, all of them together or none; a row of an instrument, minute and price stored already is
    ///     replaced. A minute of an instrument comes once in <paramref name="minutes" />.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<TradePriceMinute> minutes, CancellationToken cancellationToken);
}