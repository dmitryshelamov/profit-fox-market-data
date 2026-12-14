using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.TradePrices;

[TestFixture]
public class CoveredMinutesTests
{
    private static readonly Guid Sol = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly Guid Btc = Guid.Parse("0193a1f0-0000-7000-8000-000000000002");

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 0, second: 0, TimeSpan.Zero);

    [Test]
    public void Ranges_that_touch_or_overlap_are_merged_by_instrument_and_ranges_apart_are_not()
    {
        IReadOnlyList<CoveredMinutes> merged = CoveredMinutes.Merge(
            [
                new CoveredMinutes(Sol, Hour.AddMinutes(5), Hour.AddMinutes(6)),
                new CoveredMinutes(Sol, Hour, Hour.AddMinutes(5)),
                new CoveredMinutes(Sol, Hour.AddMinutes(4), Hour.AddMinutes(7)),
                new CoveredMinutes(Sol, Hour.AddMinutes(9), Hour.AddMinutes(10)),
                new CoveredMinutes(Btc, Hour.AddMinutes(7), Hour.AddMinutes(9))
            ]);

        Assert.That(
            merged,
            Is.EquivalentTo(
                new[]
                {
                    new CoveredMinutes(Sol, Hour, Hour.AddMinutes(7)),
                    new CoveredMinutes(Sol, Hour.AddMinutes(9), Hour.AddMinutes(10)),
                    new CoveredMinutes(Btc, Hour.AddMinutes(7), Hour.AddMinutes(9))
                }));
    }
}