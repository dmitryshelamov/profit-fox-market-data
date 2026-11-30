using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;

public static class TradingDayInternalConverter
{
    /// <summary>
    ///     The day as T-Invest told it in the schedule of <paramref name="venue" />.
    /// </summary>
    public static TradingDayInternal ToInternal(this TInvestTradingDay day, string venue)
    {
        return ToInternal(day, TradingDaySource.Exchange, venue);
    }

    /// <summary>
    ///     The day as the calendar of the settings gives it.
    /// </summary>
    public static TradingDayInternal ToCalendarInternal(this TInvestTradingDay day)
    {
        return ToInternal(day, TradingDaySource.Calendar, venue: null);
    }

    private static TradingDayInternal ToInternal(TInvestTradingDay day, TradingDaySource source, string? venue)
    {
        MainSessionInternal? session = day.MainSession is { } main ? new MainSessionInternal(main.Start, main.End, main.ClosingAuctionEnd) : null;

        return new TradingDayInternal(day.Date, session, source, venue);
    }
}