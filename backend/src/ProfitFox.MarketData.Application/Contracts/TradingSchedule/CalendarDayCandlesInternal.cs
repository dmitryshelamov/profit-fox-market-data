namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     A day of the calendar and how many minute candles of the instrument open in the hours of the main session of its period.
/// </summary>
public sealed record CalendarDayCandlesInternal(DateOnly Date, int Candles);