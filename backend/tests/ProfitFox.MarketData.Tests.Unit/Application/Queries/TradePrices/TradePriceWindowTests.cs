using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;

namespace ProfitFox.MarketData.Tests.Unit.Application.Queries.TradePrices;

[TestFixture]
public class TradePriceWindowTests
{
    private static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    [TestCase("0.0000000000000000000000000001")]
    [TestCase("0.00000000001")]
    public void A_step_below_the_least_step_is_refused(string step)
    {
        decimal tiny = decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => _ = new FootprintWindow(CandleInterval.OneHour, tiny, before: null, limit: null));
            Assert.Throws<ArgumentException>(() => _ = new ProfileWindow(Midnight, Midnight.AddDays(1), tiny));
        });
    }

    [Test]
    public void The_least_step_is_taken()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new FootprintWindow(CandleInterval.OneHour, 0.0000000001m, before: null, limit: null).Step, Is.EqualTo(0.0000000001m));
            Assert.That(new ProfileWindow(Midnight, Midnight.AddDays(1), 0.0000000001m).Step, Is.EqualTo(0.0000000001m));
        });
    }
}