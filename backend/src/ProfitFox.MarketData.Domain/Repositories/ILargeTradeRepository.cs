using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the large taker orders of the instruments.
/// </summary>
public interface ILargeTradeRepository
{
    /// <summary>
    ///     Stores the orders, all of them together or none; an order of an instrument, time and side stored already is replaced.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<LargeTrade> trades, CancellationToken cancellationToken);
}