using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.TradePrices;

[TestFixture]
public class TakerOrdersTests
{
    [SetUp]
    public void SetUp()
    {
        _orders = TakerOrders.Create();
    }

    private const decimal MinTurnover = 10_000m;

    private static readonly Guid Sol = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly Guid Btc = Guid.Parse("0193a1f0-0000-7000-8000-000000000002");

    private static readonly DateTimeOffset Time = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 21, second: 7, TimeSpan.Zero).AddMilliseconds(312);

    // The next whole second after the time of the trades.
    private static readonly DateTimeOffset NextSecond = Time.AddMilliseconds(688);

    private TakerOrders _orders = null!;

    [Test]
    public void A_fill_that_comes_after_its_order_was_taken_gives_the_whole_order_again_at_the_next_take()
    {
        _orders.Count(Sol, Time, price: 50m, size: 200m, bought: true);
        LargeTrade first = _orders.Take(NextSecond, MinTurnover).Single();

        _orders.Count(Sol, Time, price: 50m, size: 50m, bought: true);
        LargeTrade again = _orders.Take(NextSecond.AddSeconds(1), MinTurnover).Single();

        Assert.Multiple(() =>
        {
            Assert.That(first.Turnover, Is.EqualTo(10_000m));
            Assert.That(again, Is.EqualTo(new LargeTrade(Sol, Time, TradeSide.Buy, price: 50m, volume: 250m, turnover: 12_500m, fills: 2)));
        });
    }

    [Test]
    public void A_small_order_is_not_taken_as_a_large_one()
    {
        _orders.Count(Sol, Time, price: 50m, size: 199.8m, bought: true);

        Assert.That(_orders.Take(NextSecond, MinTurnover), Is.Empty);
    }

    [Test]
    public void An_order_is_taken_once_its_second_has_ended_and_once_only()
    {
        _orders.Count(Sol, Time, price: 50m, size: 200m, bought: false);

        IReadOnlyList<LargeTrade> early = _orders.Take(NextSecond.AddTicks(-1), MinTurnover);
        IReadOnlyList<LargeTrade> taken = _orders.Take(NextSecond, MinTurnover);
        IReadOnlyList<LargeTrade> again = _orders.Take(NextSecond.AddSeconds(1), MinTurnover);

        Assert.Multiple(() =>
        {
            Assert.That(early, Is.Empty);
            Assert.That(taken, Is.EqualTo(new[] { new LargeTrade(Sol, Time, TradeSide.Sell, price: 50m, volume: 200m, turnover: 10_000m, fills: 1) }));
            Assert.That(again, Is.Empty);
        });
    }

    [Test]
    public void Nine_trades_of_one_side_at_one_millisecond_are_one_order_with_their_sums_and_mean_price()
    {
        for (var fill = 0; fill < 4; fill++)
        {
            _orders.Count(Sol, Time, price: 58.10m, size: 312m, bought: true);
        }

        for (var fill = 0; fill < 5; fill++)
        {
            _orders.Count(Sol, Time, price: 58.12m, size: 312.8m, bought: true);
        }

        _orders.Count(Sol, Time.AddMilliseconds(1), price: 58.12m, size: 1000m, bought: true);
        _orders.Count(Btc, Time, price: 90000m, size: 1m, bought: true);

        LargeTrade order = _orders.Take(NextSecond, MinTurnover).Single(trade => trade.InstrumentId == Sol && trade.Time == Time);

        Assert.Multiple(() =>
        {
            Assert.That(order.Side, Is.EqualTo(TradeSide.Buy));
            Assert.That(order.Volume, Is.EqualTo(2812m));
            Assert.That(order.Turnover, Is.EqualTo(163_408.48m));
            Assert.That(order.Price, Is.EqualTo(163_408.48m / 2812m));
            Assert.That(order.Price, Is.EqualTo(58.11m).Within(0.005m));
            Assert.That(order.Fills, Is.EqualTo(9));
        });
    }

    [Test]
    public void Trades_of_two_sides_at_one_millisecond_are_two_orders()
    {
        _orders.Count(Sol, Time, price: 50m, size: 600m, bought: true);
        _orders.Count(Sol, Time, price: 50m, size: 240m, bought: false);

        IReadOnlyList<LargeTrade> taken = _orders.Take(NextSecond, MinTurnover);

        Assert.That(
            taken,
            Is.EquivalentTo(
                new[]
                {
                    new LargeTrade(Sol, Time, TradeSide.Buy, price: 50m, volume: 600m, turnover: 30_000m, fills: 1),
                    new LargeTrade(Sol, Time, TradeSide.Sell, price: 50m, volume: 240m, turnover: 12_000m, fills: 1)
                }));
    }
}