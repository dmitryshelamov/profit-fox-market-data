using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

public static class WallGenerator
{
    /// <summary>
    ///     A wall of sell orders of 240.00 that started at <paramref name="startedAt" /> at a threshold of 800 000: 3333 placed, 3033 left,
    ///     300 filled in two trades, and open unless said otherwise.
    /// </summary>
    public static Wall Generate(
        Guid instrumentId,
        DateTimeOffset startedAt,
        OrderBookSide side = OrderBookSide.Ask,
        decimal price = 240.00m,
        decimal placed = 3333m,
        decimal remaining = 3033m,
        decimal traded = 300m,
        int fills = 2,
        DateTimeOffset? endedAt = null,
        WallEnd? end = null,
        decimal threshold = 800_000m)
    {
        return new Wall(instrumentId, side, price, startedAt, endedAt, end, placed, remaining, traded, fills, threshold);
    }
}