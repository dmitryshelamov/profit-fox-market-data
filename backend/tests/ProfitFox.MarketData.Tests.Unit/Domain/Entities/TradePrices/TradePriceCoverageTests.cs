using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.TradePrices;

[TestFixture]
public class TradePriceCoverageTests
{
    private static readonly Guid Sol = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly Guid Btc = Guid.Parse("0193a1f0-0000-7000-8000-000000000002");

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 0, second: 0, TimeSpan.Zero);

    [Test]
    public void A_broken_connection_leaves_its_minute_not_covered_and_the_minute_after_the_return_covered()
    {
        var coverage = TradePriceCoverage.Create(Hour);
        coverage.Watch(Sol, Hour);
        IReadOnlyList<CoveredMinutes> before = coverage.Close(Hour.AddMinutes(5));

        // Lost at 14:05:20, back at 14:05:40.
        coverage.Lose(Sol);
        coverage.Watch(Sol, Hour.AddMinutes(5).AddSeconds(40));
        IReadOnlyList<CoveredMinutes> ofTheBreak = coverage.Close(Hour.AddMinutes(6));
        IReadOnlyList<CoveredMinutes> after = coverage.Close(Hour.AddMinutes(7));

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(new[] { new CoveredMinutes(Sol, Hour, Hour.AddMinutes(5)) }));
            Assert.That(ofTheBreak, Is.Empty);
            Assert.That(after, Is.EqualTo(new[] { new CoveredMinutes(Sol, Hour.AddMinutes(6), Hour.AddMinutes(7)) }));
        });
    }

    [Test]
    public void A_minute_lost_after_its_end_but_before_it_was_closed_is_not_covered()
    {
        var coverage = TradePriceCoverage.Create(Hour);
        coverage.Watch(Sol, Hour);

        // Lost at 14:01:02, before the minute of 14:00 is closed at 14:01:05.
        coverage.Lose(Sol);

        Assert.That(coverage.Close(Hour.AddMinutes(1)), Is.Empty);
    }

    [Test]
    public void A_start_leaves_its_minute_not_covered()
    {
        // The service starts at 14:05:20; the minute of 14:04 was closed before.
        var coverage = TradePriceCoverage.Create(Hour.AddMinutes(5));
        coverage.Watch(Sol, Hour.AddMinutes(5).AddSeconds(20));
        coverage.Watch(Btc, Hour.AddMinutes(5).AddSeconds(20));

        IReadOnlyList<CoveredMinutes> ofTheStart = coverage.Close(Hour.AddMinutes(6));
        IReadOnlyList<CoveredMinutes> after = coverage.Close(Hour.AddMinutes(8));

        Assert.Multiple(() =>
        {
            Assert.That(ofTheStart, Is.Empty);
            Assert.That(
                after,
                Is.EquivalentTo(
                    new[] { new CoveredMinutes(Sol, Hour.AddMinutes(6), Hour.AddMinutes(8)), new CoveredMinutes(Btc, Hour.AddMinutes(6), Hour.AddMinutes(8)) }));
        });
    }

    [Test]
    public void An_instrument_heard_from_the_start_of_a_minute_has_that_minute_covered()
    {
        var coverage = TradePriceCoverage.Create(Hour);
        coverage.Watch(Sol, Hour.AddMinutes(1));

        Assert.That(coverage.Close(Hour.AddMinutes(2)), Is.EqualTo(new[] { new CoveredMinutes(Sol, Hour.AddMinutes(1), Hour.AddMinutes(2)) }));
    }
}