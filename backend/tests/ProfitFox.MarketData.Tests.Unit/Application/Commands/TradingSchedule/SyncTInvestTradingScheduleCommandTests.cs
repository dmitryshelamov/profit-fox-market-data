using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Application.Commands.TradingSchedule;

[TestFixture]
public class SyncTInvestTradingScheduleCommandTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    // 22:00 UTC on Monday is 01:00 on Tuesday in Moscow.
    private static readonly DateTimeOffset LateMonday = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 22, minute: 0, second: 0, TimeSpan.Zero);

    // The day of the trading starts at the midnight of Moscow, 21:00 UTC of the day before.
    private static DateTimeOffset Midnight(int month, int day)
    {
        return new DateTimeOffset(year: 2026, month, day, hour: 0, minute: 0, second: 0, TimeSpan.FromHours(3));
    }

    [Test]
    public void A_past_period_goes_from_the_start_of_its_first_day()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 11, day: 23), new DateOnly(year: 2026, month: 11, day: 27));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, Now, venue: null);

        Assert.That((command.From, command.To), Is.EqualTo((Midnight(month: 11, day: 23), Midnight(month: 11, day: 28))));
    }

    [Test]
    public void A_period_from_today_in_moscow_starts_now_late_in_the_evening_of_utc()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 12, day: 1), new DateOnly(year: 2026, month: 12, day: 3));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, LateMonday, venue: null);

        Assert.That((command.From, command.To), Is.EqualTo((LateMonday, Midnight(month: 12, day: 4))));
    }

    [Test]
    public void A_period_from_today_starts_now_and_ends_with_its_last_day()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 11, day: 30), new DateOnly(year: 2026, month: 12, day: 3));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, Now, "MOEX");

        Assert.Multiple(() =>
        {
            Assert.That((command.From, command.To), Is.EqualTo((Now, Midnight(month: 12, day: 4))));
            Assert.That(command.Venue, Is.EqualTo("MOEX"));
            Assert.That(command.RequestedAt, Is.EqualTo(Now));
        });
    }

    [Test]
    public void A_period_from_yesterday_in_moscow_goes_from_its_start_late_in_the_evening_of_utc()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 11, day: 30), new DateOnly(year: 2026, month: 11, day: 30));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, LateMonday, venue: null);

        Assert.That((command.From, command.To), Is.EqualTo((Midnight(month: 11, day: 30), Midnight(month: 12, day: 1))));
    }

    [Test]
    public void The_read_ahead_starts_now()
    {
        var command = SyncTInvestTradingScheduleCommand.Ahead(Now, days: 7, venue: null);

        Assert.That((command.From, command.To, command.RequestedAt, command.ReadsAhead), Is.EqualTo((Now, Now.AddDays(7), Now, true)));
    }

    [Test]
    public void The_read_of_named_days_does_not_read_ahead()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 11, day: 30), new DateOnly(year: 2026, month: 12, day: 3));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, Now, venue: null);

        Assert.That(command.ReadsAhead, Is.False);
    }
}