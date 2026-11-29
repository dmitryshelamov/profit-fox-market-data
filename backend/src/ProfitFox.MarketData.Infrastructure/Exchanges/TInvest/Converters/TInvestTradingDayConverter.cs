using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.TInvest.Converters;

/// <summary>
///     Turns a day of a trading schedule of the Invest API into a day of the domain by the types of its intervals, matched exactly: the
///     continuous trading of the main session is <c>regular_trading_session_main</c>, its closing auction <c>closing_auction_main</c>.
///     A day without the first has no main session, whatever else it holds: a match by a part of the type would take
///     <c>dealer_regular_trading_session_main</c>, the hours of the dealer, for a session. <c>start_time</c> and <c>end_time</c> of the day
///     are not read: on a venue with morning and evening sessions they may span the whole day.
/// </summary>
internal static class TInvestTradingDayConverter
{
    private const string MainTrading = "regular_trading_session_main";

    private const string MainClosingAuction = "closing_auction_main";

    /// <summary>
    ///     The date T-Invest names the day by, in UTC.
    /// </summary>
    internal static DateOnly DateOf(TradingDay day)
    {
        return DateOnly.FromDateTime(day.Date.ToDateTime());
    }

    internal static TInvestTradingDay ToDomain(TradingDay day)
    {
        TradingInterval? trading = day.IsTradingDay ? day.Intervals.FirstOrDefault(interval => interval.Type == MainTrading) : null;

        if (trading is null)
        {
            return new TInvestTradingDay(DateOf(day), MainSession: null);
        }

        var end = trading.Interval.EndTs.ToDateTimeOffset();
        TradingInterval? auction = day.Intervals.FirstOrDefault(interval => interval.Type == MainClosingAuction);

        return new TInvestTradingDay(
            DateOf(day),
            new TInvestMainSession(trading.Interval.StartTs.ToDateTimeOffset(), end, auction?.Interval.EndTs.ToDateTimeOffset() ?? end));
    }
}