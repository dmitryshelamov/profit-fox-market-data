using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;

public static class TradingDayInternalConverter
{
    public static TradingDayInternal ToInternal(this TInvestTradingDay day, TradingDaySource source)
    {
        MainSessionInternal? session = day.MainSession is { } main ? new MainSessionInternal(main.Start, main.End, main.ClosingAuctionEnd) : null;

        return new TradingDayInternal(day.Date, session, source);
    }
}