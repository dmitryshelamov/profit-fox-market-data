using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.TradingSchedule;

[TestFixture]
public class TInvestMainSessionTests
{
    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 7, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset End = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 15, minute: 55, second: 0, TimeSpan.Zero);

    [TestCase(0)]
    [TestCase(-1)]
    public void A_session_that_does_not_end_after_it_starts_is_rejected(int minutesAfterStart)
    {
        DateTimeOffset end = Start.AddMinutes(minutesAfterStart);

        Assert.Throws<ArgumentException>(() => new TInvestMainSession(Start, end, end));
    }

    [Test]
    public void A_closing_auction_that_ends_before_the_trading_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new TInvestMainSession(Start, End, End.AddMinutes(-1)));
    }

    [Test]
    public void A_session_without_a_closing_auction_ends_its_auction_with_the_trading()
    {
        var session = new TInvestMainSession(Start, End, End);

        Assert.That(session.ClosingAuctionEnd, Is.EqualTo(End));
    }
}