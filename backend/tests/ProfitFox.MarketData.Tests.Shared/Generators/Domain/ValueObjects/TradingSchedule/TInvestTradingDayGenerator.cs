using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     Days of the trading of the shares of T-Invest: by default a main session of 07:00–15:55 UTC (10:00–18:55 in Moscow) with a closing
///     auction until 16:00 UTC.
/// </summary>
public static class TInvestTradingDayGenerator
{
    public static TInvestTradingDay Generate(DateOnly date, TimeOnly? end = null)
    {
        TimeOnly tradingEnd = end ?? new TimeOnly(hour: 15, minute: 55);

        return new TInvestTradingDay(
            date,
            new TInvestMainSession(At(date, new TimeOnly(hour: 7, minute: 0)), At(date, tradingEnd), At(date, tradingEnd.AddMinutes(5))));
    }

    /// <summary>
    ///     A day without a main session.
    /// </summary>
    public static TInvestTradingDay GenerateWithoutSession(DateOnly date)
    {
        return new TInvestTradingDay(date, MainSession: null);
    }

    private static DateTimeOffset At(DateOnly date, TimeOnly time)
    {
        return new DateTimeOffset(date, time, TimeSpan.Zero);
    }
}