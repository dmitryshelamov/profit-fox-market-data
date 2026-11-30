using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.TInvest.Converters;

/// <summary>
///     Turns a day of a trading schedule of the Invest API into a day of the domain by the types of its intervals, matched exactly: the
///     continuous trading of the main session is <c>regular_trading_session_main</c>, its closing auction <c>closing_auction_main</c>.
///     A day without the first has no main session, whatever else it holds: a match by a part of the type would take
///     <c>dealer_regular_trading_session_main</c>, the hours of the dealer, for a session. <c>start_time</c> and <c>end_time</c> of the day
///     are not read: on a venue with morning and evening sessions they may span the whole day. The bounds of an interval are taken up to
///     the whole minute.
/// </summary>
internal static class TInvestTradingDayConverter
{
    private const string MainTrading = "regular_trading_session_main";

    private const string MainClosingAuction = "closing_auction_main";

    /// <summary>
    ///     The date of the day of the trading T-Invest names by a moment: the day of Moscow it falls in. A day named by the midnight of UTC
    ///     (03:00 in Moscow) and one named by the midnight of Moscow (21:00 UTC of the day before) both keep their date.
    /// </summary>
    /// <exception cref="ExchangeAnswerUnusableException">T-Invest named the day by no moment.</exception>
    internal static DateOnly DateOf(TradingDay day)
    {
        if (day.Date is null)
        {
            throw new ExchangeAnswerUnusableException("T-Invest named a day of the trading without its date.");
        }

        return TInvestTradingCalendar.DateOf(day.Date.ToDateTimeOffset());
    }

    /// <exception cref="ExchangeAnswerUnusableException">
    ///     The day has no date, or its main session cannot be one: an interval without its bounds, a trading of no length, a closing auction
    ///     that ends before the trading, a start on another day of Moscow than the one the day is named by.
    /// </exception>
    internal static TInvestTradingDay ToDomain(TradingDay day)
    {
        DateOnly date = DateOf(day);
        TradingInterval? trading = day.IsTradingDay ? day.Intervals.FirstOrDefault(interval => interval.Type == MainTrading) : null;

        if (trading is null)
        {
            return new TInvestTradingDay(date, MainSession: null);
        }

        (DateTimeOffset start, DateTimeOffset end) = BoundsOf(trading, date);

        // A date and a session that disagree would put the session on the wrong day; which of them is right is not known, so neither is kept.
        if (TInvestTradingCalendar.DateOf(start) != date)
        {
            throw new ExchangeAnswerUnusableException(
                $"T-Invest named a day {date:O} by {day.Date.ToDateTimeOffset():O}, but its main session starts at {start:O}, on "
                + $"{TInvestTradingCalendar.DateOf(start):O} in Moscow.");
        }

        TradingInterval? auction = day.Intervals.FirstOrDefault(interval => interval.Type == MainClosingAuction);
        DateTimeOffset auctionEnd = auction is null ? end : BoundsOf(auction, date).End;

        try
        {
            return new TInvestTradingDay(date, new TInvestMainSession(start, end, auctionEnd));
        }
        catch (ArgumentException exception)
        {
            throw new ExchangeAnswerUnusableException($"T-Invest named a main session of {date:O} that cannot be one: {exception.Message}", exception);
        }
    }

    private static (DateTimeOffset Start, DateTimeOffset End) BoundsOf(TradingInterval interval, DateOnly date)
    {
        if (interval.Interval?.StartTs is not { } start || interval.Interval.EndTs is not { } end)
        {
            throw new ExchangeAnswerUnusableException($"T-Invest named the interval {interval.Type} of {date:O} without its bounds.");
        }

        return (UpToMinute(start.ToDateTimeOffset()), UpToMinute(end.ToDateTimeOffset()));
    }

    // T-Invest ends an interval by its last second (15:54:59) or within its last minute (15:59:30), not by the minute after; the
    // consumers take a session by whole minutes, as the calendar of the settings gives it. A bound within a minute is that of the
    // minute after; a bound on a minute stays.
    private static DateTimeOffset UpToMinute(DateTimeOffset moment)
    {
        long within = moment.Ticks % TimeSpan.TicksPerMinute;

        return within == 0 ? moment : moment.AddTicks(TimeSpan.TicksPerMinute - within);
    }
}