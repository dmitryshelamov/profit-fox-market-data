using System.Buffers.Text;
using System.Globalization;
using System.Text;

using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     Where a read of the history of walls goes on: after the wall of this start, side and price, the walls ordered from the latest start
///     back. It goes over the API as an opaque text.
/// </summary>
public sealed record WallCursor
{
    private const char Separator = '|';

    public DateTimeOffset StartedAt { get; }

    public OrderBookSide Side { get; }

    public decimal Price { get; }

    public WallCursor(DateTimeOffset startedAt, OrderBookSide side, decimal price)
    {
        StartedAt = startedAt;
        Side = side;
        Price = price;
    }

    /// <summary>
    ///     The cursor a text of <see cref="ToString" /> tells; null when the text is not one.
    /// </summary>
    public static WallCursor? Parse(string text)
    {
        try
        {
            string[] parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split(Separator);

            return parts.Length == 3
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                && ticks <= DateTimeOffset.MaxValue.UtcTicks
                && Enum.TryParse(parts[1], out OrderBookSide side)
                && Enum.IsDefined(side)
                && decimal.TryParse(parts[2], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal price)
                    ? new WallCursor(new DateTimeOffset(ticks, TimeSpan.Zero), side, price)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public override string ToString()
    {
        string text = string.Join(Separator, StartedAt.UtcTicks.ToString(CultureInfo.InvariantCulture), Side, Price.ToString(CultureInfo.InvariantCulture));

        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
    }
}