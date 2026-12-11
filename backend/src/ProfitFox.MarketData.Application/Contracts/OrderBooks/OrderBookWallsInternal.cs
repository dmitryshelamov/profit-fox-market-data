namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     The walls of a window, from the latest start back. When the window holds more than an answer gives, <see cref="Next" /> is the
///     cursor to ask the rest with; null when the answer gives all of them.
/// </summary>
public sealed record OrderBookWallsInternal(IReadOnlyList<WallInternal> Walls, string? Next);