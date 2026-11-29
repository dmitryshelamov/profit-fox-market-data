using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Application.Commands.TradingSchedule;

[TestFixture]
public class SyncTInvestTradingScheduleCommandTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static DateTimeOffset Midnight(int month, int day)
    {
        return new DateTimeOffset(year: 2026, month, day, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
    }

    [Test]
    public void A_past_period_goes_from_the_start_of_its_first_day()
    {
        var period = new TradingSchedulePeriod(new DateOnly(year: 2026, month: 11, day: 23), new DateOnly(year: 2026, month: 11, day: 27));

        var command = SyncTInvestTradingScheduleCommand.ForDays(period, Now, venue: null);

        Assert.That((command.From, command.To), Is.EqualTo((Midnight(month: 11, day: 23), Midnight(month: 11, day: 28))));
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
    public void The_read_ahead_starts_now()
    {
        var command = SyncTInvestTradingScheduleCommand.Ahead(Now, days: 7, venue: null);

        Assert.That((command.From, command.To, command.RequestedAt), Is.EqualTo((Now, Now.AddDays(7), Now)));
    }
}