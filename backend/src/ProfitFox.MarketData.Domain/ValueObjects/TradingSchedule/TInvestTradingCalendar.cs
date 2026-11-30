namespace ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     The main sessions of past days by a calendar of the settings, for the days T-Invest no longer tells: a weekday has the hours of the
///     period it falls in, in Moscow; a date of <see cref="NonTradingDates" /> has none; a Saturday or a Sunday has none unless it is one of
///     <see cref="TradingWeekendDates" />. A date before the first period is not known. Which days are past is for the caller to say: the
///     calendar never guesses today or the future.
/// </summary>
public sealed record TInvestTradingCalendar
{
    // Moscow keeps UTC+3 all year, but the time zone, not a fixed offset, is what the hours of the exchange are in.
    private static readonly TimeZoneInfo Moscow = TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow");

    /// <summary>
    ///     By the dates they start from, ascending.
    /// </summary>
    public IReadOnlyList<TInvestCalendarPeriod> Periods { get; }

    public IReadOnlySet<DateOnly> NonTradingDates { get; }

    public IReadOnlySet<DateOnly> TradingWeekendDates { get; }

    /// <exception cref="ArgumentException">The periods are not in the ascending order of their dates.</exception>
    public TInvestTradingCalendar(
        IReadOnlyList<TInvestCalendarPeriod> periods,
        IReadOnlyCollection<DateOnly> nonTradingDates,
        IReadOnlyCollection<DateOnly> tradingWeekendDates)
    {
        for (var index = 1; index < periods.Count; index++)
        {
            if (periods[index].From <= periods[index - 1].From)
            {
                throw new ArgumentException("The periods of the calendar must go by ascending dates.", nameof(periods));
            }
        }

        Periods = periods;
        NonTradingDates = nonTradingDates.ToHashSet();
        TradingWeekendDates = tradingWeekendDates.ToHashSet();
    }

    /// <summary>
    ///     The day of the trading a moment falls in: the calendar day of Moscow.
    /// </summary>
    public static DateOnly DateOf(DateTimeOffset moment)
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Moscow).DateTime);
    }

    /// <summary>
    ///     The moment the day of the trading starts: the midnight of Moscow.
    /// </summary>
    public static DateTimeOffset StartOf(DateOnly date)
    {
        return Utc(date, TimeOnly.MinValue);
    }

    /// <summary>
    ///     The day by the calendar, with its main session in UTC or none; null when the date is before the first period.
    /// </summary>
    public TInvestTradingDay? DayOf(DateOnly date)
    {
        if (HoursOf(date) is not { } hours)
        {
            return null;
        }

        bool weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

        if (NonTradingDates.Contains(date) || weekend && !TradingWeekendDates.Contains(date))
        {
            return new TInvestTradingDay(date, MainSession: null);
        }

        return new TInvestTradingDay(date, hours);
    }

    /// <summary>
    ///     The hours of the main session of the period the date falls in, in UTC, whether the day trades or not; null when the date is before
    ///     the first period. A check of the calendar looks for the candles of a day without a session in these hours.
    /// </summary>
    public TInvestMainSession? HoursOf(DateOnly date)
    {
        TInvestCalendarPeriod? period = Periods.LastOrDefault(period => period.From <= date);

        return period is null ? null : new TInvestMainSession(Utc(date, period.MainStart), Utc(date, period.MainEnd), Utc(date, period.ClosingAuctionEnd));
    }

    private static DateTimeOffset Utc(DateOnly date, TimeOnly time)
    {
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), Moscow), TimeSpan.Zero);
    }
}