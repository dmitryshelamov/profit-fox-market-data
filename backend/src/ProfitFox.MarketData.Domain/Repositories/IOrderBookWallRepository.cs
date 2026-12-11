using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Domain.Repositories;

/// <summary>
///     Stores the walls of the order books of the instruments that stood long enough to be kept, by instrument, start, side and price.
/// </summary>
public interface IOrderBookWallRepository
{
    /// <summary>
    ///     Stores the walls as they are now, saved at <paramref name="savedAt" />, all of them together or none; a wall stored already is
    ///     replaced. A wall comes once in <paramref name="walls" />.
    /// </summary>
    Task SaveAsync(IReadOnlyCollection<Wall> walls, DateTimeOffset savedAt, CancellationToken cancellationToken);

    /// <summary>
    ///     The walls of every instrument stored as open, each with when it was saved the last time.
    /// </summary>
    Task<IReadOnlyList<StoredWall>> GetOpenAsync(CancellationToken cancellationToken);
}