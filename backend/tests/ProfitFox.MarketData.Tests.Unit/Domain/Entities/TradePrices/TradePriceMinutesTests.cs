using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.TradePrices;

[TestFixture]
public class TradePriceMinutesTests
{
    [SetUp]
    public void SetUp()
    {
        _minutes = TradePriceMinutes.Create(TimeSpan.FromSeconds(5), Minute);
    }

    private static readonly Guid Sol = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly Guid Btc = Guid.Parse("0193a1f0-0000-7000-8000-000000000002");

    private static readonly DateTimeOffset Minute = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 5, second: 0, TimeSpan.Zero);

    private TradePriceMinutes _minutes = null!;

    [Test]
    public void A_late_trade_comes_into_its_minute_before_it_is_closed()
    {
        // The trade of 14:05 comes at 14:06:03, the minute is closed at 14:06:05.
        _minutes.Count(Sol, Minute.AddSeconds(30), price: 58.10m, size: 2m, bought: true);
        bool counted = _minutes.Count(Sol, Minute.AddSeconds(59.9), price: 58.10m, size: 1m, bought: true);

        TradePriceMinute minute = _minutes.Close(Minute.AddMinutes(1).AddSeconds(5)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(counted, Is.True);
            Assert.That(minute.Rows, Is.EqualTo(new[] { new TradePriceRow(price: 58.10m, buyVolume: 3m, sellVolume: 0m, buyCount: 2, sellCount: 0) }));
        });
    }

    [Test]
    public void A_minute_is_closed_once_the_late_seconds_after_its_end_have_passed_and_not_before()
    {
        _minutes.Count(Sol, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);

        IReadOnlyList<TradePriceMinute> early = _minutes.Close(Minute.AddMinutes(1).AddSeconds(4.999));
        IReadOnlyList<TradePriceMinute> closed = _minutes.Close(Minute.AddMinutes(1).AddSeconds(5));
        IReadOnlyList<TradePriceMinute> again = _minutes.Close(Minute.AddMinutes(1).AddSeconds(6));

        Assert.Multiple(() =>
        {
            Assert.That(early, Is.Empty);
            Assert.That(closed.Select(minute => minute.Time), Is.EqualTo(new[] { Minute }));
            Assert.That(again, Is.Empty);
        });
    }

    [Test]
    public void A_trade_at_the_start_of_a_minute_is_of_that_minute_and_not_of_the_one_before()
    {
        _minutes.Count(Sol, Minute.AddSeconds(59.999), price: 58.10m, size: 1m, bought: true);
        _minutes.Count(Sol, Minute.AddMinutes(1), price: 58.20m, size: 4m, bought: false);

        IReadOnlyList<TradePriceMinute> first = _minutes.Close(Minute.AddMinutes(1).AddSeconds(5));
        IReadOnlyList<TradePriceMinute> second = _minutes.Close(Minute.AddMinutes(2).AddSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(first.Single().Time, Is.EqualTo(Minute));
            Assert.That(first.Single().Rows.Single().Price, Is.EqualTo(58.10m));
            Assert.That(second.Single().Time, Is.EqualTo(Minute.AddMinutes(1)));
            Assert.That(second.Single().Rows, Is.EqualTo(new[] { new TradePriceRow(price: 58.20m, buyVolume: 0m, sellVolume: 4m, buyCount: 0, sellCount: 1) }));
        });
    }

    [Test]
    public void A_trade_of_a_minute_before_the_ones_closed_at_the_start_is_not_counted()
    {
        // The service starts at 14:05:20: the minute of 14:04 was closed by the run before it.
        bool counted = _minutes.Count(Sol, Minute.AddSeconds(-10), price: 58.10m, size: 1m, bought: true);

        Assert.Multiple(() =>
        {
            Assert.That(counted, Is.False);
            Assert.That(_minutes.Close(Minute.AddMinutes(1).AddSeconds(5)), Is.Empty);
        });
    }

    [Test]
    public void A_trade_of_a_minute_closed_already_is_not_counted_and_leaves_its_rows_as_they_were()
    {
        _minutes.Count(Sol, Minute.AddSeconds(10), price: 58.10m, size: 2m, bought: true);
        _minutes.Close(Minute.AddMinutes(1).AddSeconds(5));

        // The trade of 14:05 comes at 14:06:09.
        bool counted = _minutes.Count(Sol, Minute.AddSeconds(20), price: 58.10m, size: 7m, bought: true);
        bool countedOfNoRow = _minutes.Count(Btc, Minute.AddSeconds(20), price: 90000m, size: 1m, bought: true);

        Assert.Multiple(() =>
        {
            Assert.That(counted, Is.False);
            Assert.That(countedOfNoRow, Is.False);
            Assert.That(_minutes.Close(Minute.AddMinutes(2).AddSeconds(5)), Is.Empty);
        });
    }

    [Test]
    public void Three_trades_at_two_prices_make_two_rows_by_ascending_price_with_the_volume_and_count_of_each_side()
    {
        _minutes.Count(Sol, Minute.AddSeconds(1), price: 58.11m, size: 3m, bought: true);
        _minutes.Count(Sol, Minute.AddSeconds(2), price: 58.10m, size: 2m, bought: true);
        _minutes.Count(Sol, Minute.AddSeconds(3), price: 58.10m, size: 1.5m, bought: false);
        _minutes.Count(Btc, Minute.AddSeconds(4), price: 90000m, size: 0.1m, bought: false);

        IReadOnlyList<TradePriceMinute> closed = _minutes.Close(Minute.AddMinutes(1).AddSeconds(5));

        TradePriceMinute sol = closed.Single(minute => minute.InstrumentId == Sol);
        Assert.Multiple(() =>
        {
            Assert.That(closed, Has.Count.EqualTo(2));
            Assert.That(sol.Time, Is.EqualTo(Minute));
            Assert.That(
                sol.Rows,
                Is.EqualTo(
                    new[]
                    {
                        new TradePriceRow(price: 58.10m, buyVolume: 2m, sellVolume: 1.5m, buyCount: 1, sellCount: 1),
                        new TradePriceRow(price: 58.11m, buyVolume: 3m, sellVolume: 0m, buyCount: 1, sellCount: 0)
                    }));
        });
    }
}