using ProfitFox.MarketData.Application.Queries.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Application.Queries.TradingSchedule;

[TestFixture]
public class TradingSchedulePeriodTests
{
    [Test]
    public void A_period_longer_than_366_days_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => _ = new TradingSchedulePeriod(new DateOnly(year: 2025, month: 1, day: 1), new DateOnly(year: 2026, month: 11, day: 30)));
    }

    [Test]
    public void A_period_of_366_days_is_taken()
    {
        var from = new DateOnly(year: 2025, month: 11, day: 30);

        Assert.DoesNotThrow(() => _ = new TradingSchedulePeriod(from, from.AddDays(365)));
    }

    [Test]
    public void A_period_of_one_day_is_taken()
    {
        var day = new DateOnly(year: 2026, month: 11, day: 30);

        Assert.DoesNotThrow(() => _ = new TradingSchedulePeriod(day, day));
    }

    [Test]
    public void A_period_that_ends_before_it_starts_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => _ = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 12, day: 2), new DateOnly(year: 2026, month: 12, day: 1)));
    }
}