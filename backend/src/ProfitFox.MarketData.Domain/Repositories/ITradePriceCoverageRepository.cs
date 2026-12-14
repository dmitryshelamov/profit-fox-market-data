using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores which minutes of the instruments are collected whole, as ranges.
/// </summary>
public interface ITradePriceCoverageRepository
{
    /// <summary>
    ///     Adds the ranges, all of them together or none: the stored ranges of an instrument they touch or overlap and they themselves
    ///     become one.
    /// </summary>
    Task AddAsync(IReadOnlyCollection<CoveredMinutes> covered, CancellationToken cancellationToken);
}