using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.OrderBooks;

[TestFixture]
public class OrderBookMapAccumulatorTests
{
    private static readonly Guid InstrumentId = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly DateTimeOffset Period = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static OrderBook Book(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        var book = OrderBook.Create(depth: 1000);
        book.Snapshot(bids, asks);

        return book;
    }

    private static void Add(OrderBookMapAccumulator column, OrderBook book, int samples)
    {
        for (var sample = 0; sample < samples; sample++)
        {
            column.Add(book, book.Sample(column.Time.AddSeconds(column.Samples))!);
        }
    }

    [Test]
    public void A_level_farther_than_ten_percent_from_the_mid_is_not_on_the_map()
    {
        var column = OrderBookMapAccumulator.Start(InstrumentId, Period);
        OrderBook book = Book(
            [new OrderBookLevel(price: 99.9m, size: 1m), new OrderBookLevel(price: 95m, size: 1m), new OrderBookLevel(price: 85m, size: 1m)],
            [new OrderBookLevel(price: 100.1m, size: 1m)]);

        Add(column, book, samples: 1);

        OrderBookMapColumn map = column.ToColumn()!;
        Assert.Multiple(() =>
        {
            Assert.That(map.BidFrom, Is.EqualTo(OrderBookMapGrid.Row(95m)));
            Assert.That(map.ValueAt(OrderBookSide.Bid, OrderBookMapGrid.Row(95m)), Is.EqualTo(95).Within(1e-9));
            Assert.That(map.ValueAt(OrderBookSide.Bid, OrderBookMapGrid.Row(85m)), Is.Zero);
            Assert.That(map.Bids.Sum(), Is.EqualTo(99.9 + 95).Within(1e-9));
        });
    }

    [Test]
    public void A_level_that_stood_half_the_period_is_worth_half_its_value_in_the_column()
    {
        // A wall of sell orders worth 1 000 000 at 238.42, row 5476, for 150 of the 300 samples of the period.
        var column = OrderBookMapAccumulator.Start(InstrumentId, Period);
        OrderBook calm = Book([new OrderBookLevel(price: 238.30m, size: 1m)], [new OrderBookLevel(price: 238.42m, size: 1m)]);
        OrderBook wall = Book([new OrderBookLevel(price: 238.30m, size: 1m)], [new OrderBookLevel(price: 238.42m, 1_000_000m / 238.42m)]);

        Add(column, wall, samples: 150);
        Add(column, calm, samples: 150);

        OrderBookMapColumn map = column.ToColumn()!;
        Assert.Multiple(() =>
        {
            Assert.That(map.Interval, Is.EqualTo(MapInterval.FiveMinutes));
            Assert.That(map.Time, Is.EqualTo(Period));
            Assert.That(map.Samples, Is.EqualTo(300));
            Assert.That(map.ValueAt(OrderBookSide.Ask, 5476), Is.EqualTo(500_000 + 238.42 / 2).Within(1e-6));
        });
    }

    [Test]
    public void A_period_without_samples_has_no_column()
    {
        Assert.That(OrderBookMapAccumulator.Start(InstrumentId, Period).ToColumn(), Is.Null);
    }

    [Test]
    public void The_rows_of_a_side_between_its_levels_are_on_the_map_with_nothing()
    {
        var column = OrderBookMapAccumulator.Start(InstrumentId, Period);
        OrderBook book = Book(
            [new OrderBookLevel(price: 99.9m, size: 1m)],
            [new OrderBookLevel(price: 100.1m, size: 1m), new OrderBookLevel(price: 101m, size: 2m)]);

        Add(column, book, samples: 2);

        OrderBookMapColumn map = column.ToColumn()!;
        Assert.Multiple(() =>
        {
            Assert.That(map.AskFrom, Is.EqualTo(OrderBookMapGrid.Row(100.1m)));
            Assert.That(map.Asks, Has.Count.EqualTo(OrderBookMapGrid.Row(101m) - OrderBookMapGrid.Row(100.1m) + 1));
            Assert.That(map.Asks[0], Is.EqualTo(100.1).Within(1e-9));
            Assert.That(map.Asks[^1], Is.EqualTo(202).Within(1e-9));
            Assert.That(map.Asks.Skip(1).SkipLast(1), Is.All.Zero);
        });
    }
}