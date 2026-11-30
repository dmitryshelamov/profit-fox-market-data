using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Contracts;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule.Converters;

internal static class TInvestTradingDayDbConverter
{
    internal static TInvestTradingDayDb FromDomain(TInvestTradingDay day)
    {
        return new TInvestTradingDayDb
        {
            Date = day.Date.ToDateTime(TimeOnly.MinValue),
            MainStartsAt = day.MainSession?.Start,
            MainEndsAt = day.MainSession?.End,
            ClosingAuctionEndsAt = day.MainSession?.ClosingAuctionEnd
        };
    }

    // The check of the table keeps the three bounds together, so the start tells whether the day has a main session.
    internal static TInvestTradingDay ToDomain(TInvestTradingDayDb row)
    {
        TInvestMainSession? session = row.MainStartsAt is { } start
            ? new TInvestMainSession(start.ToUniversalTime(), row.MainEndsAt!.Value.ToUniversalTime(), row.ClosingAuctionEndsAt!.Value.ToUniversalTime())
            : null;

        return new TInvestTradingDay(DateOnly.FromDateTime(row.Date), session);
    }
}