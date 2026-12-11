using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     The order book of a collected contract as its last sample left it: the values of the sample, the threshold of a wall, none for the
///     first hour of samples, and the walls that stand.
/// </summary>
public sealed record LiveOrderBook(OrderBookSample Sample, decimal? WallThreshold, IReadOnlyList<Wall> Walls);