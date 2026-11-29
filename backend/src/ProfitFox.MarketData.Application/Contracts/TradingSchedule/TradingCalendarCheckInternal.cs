namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     Where the calendar of the settings and the stored candles of an instrument disagree: <see cref="SessionWithoutCandles" />, the days the
///     calendar gives a main session and no candle opens in its continuous trading; <see cref="CandlesWithoutSession" />, the days it gives
///     none and candles open in the hours of its period. <see cref="NotCovered" /> are the days storage does not hold all the minutes of
///     those hours of, which tell nothing either way.
/// </summary>
public sealed record TradingCalendarCheckInternal(
    IReadOnlyList<DateOnly> SessionWithoutCandles,
    IReadOnlyList<CalendarDayCandlesInternal> CandlesWithoutSession,
    IReadOnlyList<DateOnly> NotCovered);