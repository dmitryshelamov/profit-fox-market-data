using System.Text.Json.Serialization;

namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     Who told of a day of the trading: <see cref="Exchange" />, T-Invest itself, or <see cref="Calendar" />, the calendar of the settings,
///     for a past day T-Invest no longer tells. Lowercase in the JSON, as the <c>exchange</c> of a listing.
/// </summary>
public enum TradingDaySource
{
    [JsonStringEnumMemberName("exchange")]
    Exchange,

    [JsonStringEnumMemberName("calendar")]
    Calendar
}