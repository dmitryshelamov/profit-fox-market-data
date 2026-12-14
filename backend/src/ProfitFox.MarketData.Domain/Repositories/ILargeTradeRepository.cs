using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the large taker orders of the instruments.
/// </summary>
public interface ILargeTradeRepository
{
    /// <summary>
    ///     Stores the orders, all of them together or none; an order of an instrument, time and side stored already is replaced when the new
    ///     one has a larger turnover, and stays as it is otherwise: a stored order never shrinks.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<LargeTrade> trades, CancellationToken cancellationToken);
}