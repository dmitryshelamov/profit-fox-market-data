namespace ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

/// <summary>
///     The periods of the columns of the map of an order book, in UTC: the five minutes are sampled live, the longer ones are built from
///     them once they end.
/// </summary>
public enum MapInterval
{
    FiveMinutes,
    FifteenMinutes,
    OneHour,
    FourHours,
    OneDay
}