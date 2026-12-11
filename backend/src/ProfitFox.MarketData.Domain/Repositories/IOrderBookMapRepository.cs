using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the columns of the maps of the order books of the instruments, by instrument, interval and time, each interval as long as
///     its columns are kept: five minutes for 10 days, 15 minutes to 4 hours for 90 days, a day for 730 days.
/// </summary>
public interface IOrderBookMapRepository
{
    /// <summary>
    ///     Stores the columns, all of them together or none; a column stored already is replaced. A column comes once in
    ///     <paramref name="columns" />.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<OrderBookMapColumn> columns, CancellationToken cancellationToken);

    /// <summary>
    ///     The instruments with columns of five minutes in <c>[from, until)</c>.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetInstrumentsWithFiveMinutesAsync(DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>
    ///     The columns of five minutes of the instrument in <c>[from, until)</c>, oldest first.
    /// </summary>
    Task<IReadOnlyList<OrderBookMapColumn>> GetFiveMinutesAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
}