using System.Buffers.Text;
using System.Globalization;
using System.Text;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     Where a read of large orders goes on: the order of this time and side, which with the instrument is the key of an order. The
///     orders are ordered by time and then by side, a buy before a sell. It goes over the API as an opaque text.
/// </summary>
public sealed record LargeTradeCursor
{
    private const char Separator = '|';

    public DateTimeOffset Time { get; }

    public TradeSide Side { get; }

    public LargeTradeCursor(DateTimeOffset time, TradeSide side)
    {
        Time = time;
        Side = side;
    }

    /// <summary>
    ///     The cursor a text of <see cref="ToString" /> tells; null when the text is not one.
    /// </summary>
    public static LargeTradeCursor? Parse(string text)
    {
        try
        {
            string[] parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split(Separator);

            return parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                && ticks <= DateTimeOffset.MaxValue.UtcTicks
                && Enum.TryParse(parts[1], out TradeSide side)
                && Enum.IsDefined(side)
                    ? new LargeTradeCursor(new DateTimeOffset(ticks, TimeSpan.Zero), side)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public override string ToString()
    {
        string text = string.Join(Separator, Time.UtcTicks.ToString(CultureInfo.InvariantCulture), Side);

        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
    }
}