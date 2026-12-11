using System.Text.Json;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Contracts.OrderBooks.Converters;

public static class WallInternalConverter
{
    /// <summary>
    ///     The side and the end go by their names in camel case: <c>bid</c>, <c>outOfView</c>.
    /// </summary>
    public static WallInternal ToInternal(this Wall wall)
    {
        return new WallInternal(
            JsonNamingPolicy.CamelCase.ConvertName(wall.Side.ToString()),
            wall.Price,
            wall.StartedAt,
            wall.EndedAt,
            wall.End is { } end ? JsonNamingPolicy.CamelCase.ConvertName(end.ToString()) : null,
            wall.Placed,
            wall.Remaining,
            wall.Filled,
            wall.Cancelled,
            wall.Fills);
    }
}