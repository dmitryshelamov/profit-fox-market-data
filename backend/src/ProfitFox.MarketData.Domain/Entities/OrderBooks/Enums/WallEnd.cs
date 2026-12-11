namespace ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

/// <summary>
///     How a wall ended: eaten by trades at least as much as it was taken away, taken away more than eaten, out of the part of the book
///     Bybit shows, or not known because the book was not collected when it went.
/// </summary>
public enum WallEnd
{
    Filled,
    Cancelled,
    OutOfView,
    Lost
}