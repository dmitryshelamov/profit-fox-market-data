using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;

namespace ProfitFox.MarketData.Tests.Unit.Application.Queries;

[TestFixture]
public class PointWindowTests
{
    private static readonly DateTimeOffset Noon = new DateTimeOffset(year: 2026, month: 11, day: 14, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 8, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    [Test]
    public void A_window_may_start_and_end_at_any_moment_and_be_of_any_length()
    {
        Assert.That(() => new PointWindow(Noon.AddSeconds(17), Noon.AddDays(400)), Throws.Nothing);
    }

    [Test]
    public void A_window_that_does_not_end_after_it_starts_is_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PointWindow(Noon, Noon), Throws.ArgumentException);
            Assert.That(() => new PointWindow(Noon.AddMinutes(1), Noon), Throws.ArgumentException);
        });
    }

    [Test]
    public void A_window_without_an_interval_has_none()
    {
        Assert.That(new PointWindow(Noon, Noon.AddHours(1)).Interval, Is.Null);
    }

    [Test]
    public void A_window_of_an_interval_starts_and_ends_where_intervals_start()
    {
        var window = new PointWindow(Midnight.AddHours(10), Midnight.AddHours(12), CandleInterval.OneHour);

        Assert.That(window.Interval, Is.EqualTo(CandleInterval.OneHour));
    }

    [Test]
    public void A_window_of_an_interval_may_be_of_any_length()
    {
        Assert.That(() => new PointWindow(Midnight.AddDays(-2000), Midnight, CandleInterval.FiveMinutes), Throws.Nothing);
    }

    [Test]
    public void A_window_of_an_interval_that_starts_or_ends_inside_an_interval_is_rejected()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                () => new PointWindow(Midnight.AddHours(10).AddMinutes(30), Midnight.AddHours(12), CandleInterval.OneHour),
                Throws.ArgumentException);
            Assert.That(
                () => new PointWindow(Midnight.AddHours(10), Midnight.AddHours(11).AddMinutes(30), CandleInterval.OneHour),
                Throws.ArgumentException);
            Assert.That(() => new PointWindow(Midnight.AddHours(2), Midnight.AddHours(8), CandleInterval.FourHours), Throws.ArgumentException);
        });
    }

    [Test]
    public void A_window_of_minutes_is_rejected()
    {
        Assert.That(() => new PointWindow(Midnight, Midnight.AddHours(1), CandleInterval.OneMinute), Throws.ArgumentException);
    }

    [Test]
    public void A_window_of_an_interval_that_does_not_end_after_it_starts_is_rejected()
    {
        Assert.That(() => new PointWindow(Midnight, Midnight, CandleInterval.OneHour), Throws.ArgumentException);
    }
}