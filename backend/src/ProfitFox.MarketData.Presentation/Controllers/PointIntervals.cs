using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Presentation.Controllers;

/// <summary>
///     The intervals the reads of points gather a window into, as a request names them: the intervals of candles but the minute, which is
///     the read without an interval. A request that names any other, an empty one too, is refused, never read as no interval.
/// </summary>
internal static class PointIntervals
{
    public const string Parameter = "interval";

    private static readonly Dictionary<string, CandleInterval> Intervals = new Dictionary<string, CandleInterval>
    {
        ["5m"] = CandleInterval.FiveMinutes,
        ["15m"] = CandleInterval.FifteenMinutes,
        ["1h"] = CandleInterval.OneHour,
        ["4h"] = CandleInterval.FourHours,
        ["1d"] = CandleInterval.OneDay
    };

    public static string Unknown { get; } = $"The interval must be one of {string.Join(", ", Intervals.Keys)}.";

    /// <summary>
    ///     The interval the request names in <paramref name="value" />, or null when it names none; false when it names one the reads do
    ///     not gather into. The binding turns an empty value into null, so the query itself tells whether the parameter was given.
    /// </summary>
    public static bool TryRead(HttpRequest request, string? value, out CandleInterval? interval)
    {
        interval = null;

        if (!request.Query.ContainsKey(Parameter))
        {
            return true;
        }

        if (value is null || !Intervals.TryGetValue(value, out CandleInterval named))
        {
            return false;
        }

        interval = named;

        return true;
    }
}