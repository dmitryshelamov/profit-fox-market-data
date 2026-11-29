using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>TradingSchedule:TInvest:Calendar</c> section: the main sessions of the past days T-Invest no longer tells, by periods of hours
///     in Moscow, each until the next one starts, and the dates the weekdays and weekends break the rule on. Its values come from the
///     notices of MOEX and are checked against the stored candles.
/// </summary>
public sealed class TInvestTradingCalendarSettings
{
    /// <summary>
    ///     By ascending dates.
    /// </summary>
    public TInvestCalendarPeriodSettings[] Periods { get; init; } = [];

    /// <summary>
    ///     Weekdays without trading: the holidays of MOEX.
    /// </summary>
    public DateOnly[] NonTradingDates { get; init; } = [];

    /// <summary>
    ///     Saturdays and Sundays MOEX traded on as on a weekday.
    /// </summary>
    public DateOnly[] TradingWeekendDates { get; init; } = [];

    /// <exception cref="ArgumentException">The periods are not by ascending dates, or the hours of one are not in order.</exception>
    public TInvestTradingCalendar ToDomain()
    {
        return new TInvestTradingCalendar(
            [.. Periods.Select(period => new TInvestCalendarPeriod(period.From, period.MainStart, period.MainEnd, period.ClosingAuctionEnd))],
            NonTradingDates,
            TradingWeekendDates);
    }
}