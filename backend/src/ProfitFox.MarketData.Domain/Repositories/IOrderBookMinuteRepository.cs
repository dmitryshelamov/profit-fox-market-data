using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the minutes of the order books of the instruments: the mean of each value over the samples of a minute.
/// </summary>
public interface IOrderBookMinuteRepository
{
    /// <summary>
    ///     Stores the minutes, all of them together or none; a minute of an instrument stored already is replaced. A minute of an
    ///     instrument comes once in <paramref name="minutes" />.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<OrderBookMinute> minutes, CancellationToken cancellationToken);
}