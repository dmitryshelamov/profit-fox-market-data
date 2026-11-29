using ProfitFox.MarketData.Application.Ports.TradingSchedule;

namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;

public static class TradingScheduleDryRunInternalConverter
{
    public static TradingScheduleDryRunInternal ToDryRunInternal(this TInvestTradingSchedule answer, string venue, string? rejection)
    {
        return new TradingScheduleDryRunInternal(venue, answer.IntervalTypes, [.. answer.Days.Select(day => day.ToInternal(TradingDaySource.Exchange))], rejection);
    }
}