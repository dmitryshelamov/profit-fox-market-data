using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.TradingSchedule;

[TestFixture]
public class TInvestTradingCalendarTests
{
    private static readonly TInvestCalendarPeriod Before = new TInvestCalendarPeriod(
        new DateOnly(year: 2025, month: 11, day: 1),
        new TimeOnly(hour: 10, minute: 0),
        new TimeOnly(hour: 18, minute: 40),
        new TimeOnly(hour: 18, minute: 50));

    private static readonly TInvestCalendarPeriod After = new TInvestCalendarPeriod(
        new DateOnly(year: 2026, month: 3, day: 23),
        new TimeOnly(hour: 10, minute: 0),
        new TimeOnly(hour: 18, minute: 55),
        new TimeOnly(hour: 19, minute: 0));

    private static readonly TInvestTradingCalendar Calendar = new TInvestTradingCalendar(
        [Before, After],
        [new DateOnly(year: 2026, month: 1, day: 1)],
        [new DateOnly(year: 2026, month: 2, day: 28)]);

    private static DateTimeOffset Utc(DateOnly date, int hour, int minute)
    {
        return new DateTimeOffset(date, new TimeOnly(hour, minute), TimeSpan.Zero);
    }

    [TestCase(10, 0, 10, 0)]
    [TestCase(18, 40, 18, 39)]
    public void A_period_whose_trading_does_not_end_after_it_starts_or_whose_auction_ends_before_it_is_rejected(
        int endHour,
        int endMinute,
        int auctionEndHour,
        int auctionEndMinute)
    {
        Assert.Throws<ArgumentException>(() => _ = new TInvestCalendarPeriod(
            new DateOnly(year: 2026, month: 1, day: 1),
            new TimeOnly(hour: 10, minute: 0),
            new TimeOnly(endHour, endMinute),
            new TimeOnly(auctionEndHour, auctionEndMinute)));
    }

    [Test]
    public void A_date_before_the_first_period_is_not_known()
    {
        Assert.That(Calendar.DayOf(new DateOnly(year: 2025, month: 10, day: 31)), Is.Null);
    }

    [Test]
    public void A_holiday_has_no_main_session()
    {
        var newYear = new DateOnly(year: 2026, month: 1, day: 1);

        Assert.That(Calendar.DayOf(newYear), Is.EqualTo(new TInvestTradingDay(newYear, MainSession: null)));
    }

    [Test]
    public void A_saturday_has_no_main_session()
    {
        var saturday = new DateOnly(year: 2026, month: 2, day: 14);

        Assert.That(Calendar.DayOf(saturday), Is.EqualTo(new TInvestTradingDay(saturday, MainSession: null)));
    }

    [Test]
    public void A_saturday_of_the_list_of_trading_weekends_has_the_main_session_of_its_period()
    {
        var saturday = new DateOnly(year: 2026, month: 2, day: 28);

        Assert.That(
            Calendar.DayOf(saturday)?.MainSession,
            Is.EqualTo(new TInvestMainSession(Utc(saturday, hour: 7, minute: 0), Utc(saturday, hour: 15, minute: 40), Utc(saturday, hour: 15, minute: 50))));
    }

    [Test]
    public void A_weekday_after_the_shift_of_the_hours_has_the_new_main_session()
    {
        var monday = new DateOnly(year: 2026, month: 3, day: 23);

        Assert.That(
            Calendar.DayOf(monday),
            Is.EqualTo(
                new TInvestTradingDay(
                    monday,
                    new TInvestMainSession(Utc(monday, hour: 7, minute: 0), Utc(monday, hour: 15, minute: 55), Utc(monday, hour: 16, minute: 0)))));
    }

    [Test]
    public void A_weekday_before_the_shift_of_the_hours_has_the_old_main_session()
    {
        var friday = new DateOnly(year: 2026, month: 3, day: 20);

        Assert.That(
            Calendar.DayOf(friday),
            Is.EqualTo(
                new TInvestTradingDay(
                    friday,
                    new TInvestMainSession(Utc(friday, hour: 7, minute: 0), Utc(friday, hour: 15, minute: 40), Utc(friday, hour: 15, minute: 50)))));
    }

    [Test]
    public void Periods_not_in_the_order_of_their_dates_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => _ = new TInvestTradingCalendar([After, Before], [], []));
    }

    [Test]
    public void The_date_of_a_moment_is_the_day_of_Moscow()
    {
        Assert.That(
            TInvestTradingCalendar.DateOf(new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 21, minute: 30, second: 0, TimeSpan.Zero)),
            Is.EqualTo(new DateOnly(year: 2026, month: 12, day: 1)));
    }

    [Test]
    public void The_hours_of_a_holiday_are_those_of_its_period_and_none_before_the_first()
    {
        var holiday = new DateOnly(year: 2026, month: 1, day: 1);

        TInvestMainSession? hours = Calendar.HoursOf(holiday);

        Assert.Multiple(() =>
        {
            Assert.That(hours, Is.EqualTo(new TInvestMainSession(Utc(holiday, hour: 7, minute: 0), Utc(holiday, hour: 15, minute: 40), Utc(holiday, hour: 15, minute: 50))));
            Assert.That(Calendar.HoursOf(new DateOnly(year: 2025, month: 10, day: 31)), Is.Null);
        });
    }
}