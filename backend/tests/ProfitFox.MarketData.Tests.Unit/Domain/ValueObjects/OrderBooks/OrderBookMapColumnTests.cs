using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.OrderBooks;

[TestFixture]
public class OrderBookMapColumnTests
{
    private static readonly Guid InstrumentId = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static OrderBookMapColumn FiveMinutes(DateTimeOffset time, int samples, int askFrom, params double[] asks)
    {
        return new OrderBookMapColumn(InstrumentId, MapInterval.FiveMinutes, time, samples, bidFrom: 5470, [1000], askFrom, asks);
    }

    [Test]
    public void A_column_of_an_hour_is_the_mean_of_its_columns_of_five_minutes_weighted_by_their_samples_a_row_missing_from_one_counting_as_nothing()
    {
        OrderBookMapColumn[] fiveMinutes =
        [
            FiveMinutes(Hour, samples: 300, askFrom: 5476, 600_000),
            FiveMinutes(Hour.AddMinutes(5), samples: 300, askFrom: 5480, 100)
        ];

        OrderBookMapColumn hour = OrderBookMapColumn.Combine(fiveMinutes, MapInterval.OneHour, Hour)!;

        Assert.Multiple(() =>
        {
            Assert.That(hour.Interval, Is.EqualTo(MapInterval.OneHour));
            Assert.That(hour.Time, Is.EqualTo(Hour));
            Assert.That(hour.Samples, Is.EqualTo(600));
            Assert.That(hour.ValueAt(OrderBookSide.Ask, 5476), Is.EqualTo(300_000).Within(1e-9));
            Assert.That(hour.ValueAt(OrderBookSide.Ask, 5480), Is.EqualTo(50).Within(1e-9));
            Assert.That(hour.AskFrom, Is.EqualTo(5476));
            Assert.That(hour.Asks, Has.Count.EqualTo(5));
            Assert.That(hour.ValueAt(OrderBookSide.Bid, 5470), Is.EqualTo(1000).Within(1e-9));
        });
    }

    [Test]
    public void A_column_of_an_hour_from_its_twelve_columns_of_five_minutes_is_the_mean_over_every_sample_of_the_hour()
    {
        // A level of 100.1 whose size changes every minute, sampled a different number of times in each five minutes.
        var hour = OrderBookMapAccumulator.Start(InstrumentId, Hour);
        var fiveMinutes = new List<OrderBookMapColumn>();

        for (var period = 0; period < 12; period++)
        {
            var column = OrderBookMapAccumulator.Start(InstrumentId, Hour.AddMinutes(period * 5));

            for (var sample = 0; sample < 100 + period * 17; sample++)
            {
                var book = OrderBook.Create(depth: 1000);
                book.Snapshot([new OrderBookLevel(price: 99.9m, size: 1m)], [new OrderBookLevel(price: 100.1m, 1 + (period * 7 + sample) % 13)]);
                OrderBookSample taken = book.Sample(column.Time.AddSeconds(sample))!;
                column.Add(book, taken);
                hour.Add(book, taken);
            }

            fiveMinutes.Add(column.ToColumn()!);
        }

        OrderBookMapColumn combined = OrderBookMapColumn.Combine(fiveMinutes, MapInterval.OneHour, Hour)!;
        OrderBookMapColumn direct = hour.ToColumn()!;

        Assert.Multiple(() =>
        {
            Assert.That(combined.Samples, Is.EqualTo(direct.Samples));
            Assert.That(
                combined.ValueAt(OrderBookSide.Ask, OrderBookMapGrid.Row(100.1m)),
                Is.EqualTo(direct.ValueAt(OrderBookSide.Ask, OrderBookMapGrid.Row(100.1m))).Within(1e-6));
        });
    }

    [Test]
    public void A_column_of_a_day_starts_at_the_midnight_of_the_day()
    {
        DateTimeOffset midnight = Hour.AddHours(-10);

        OrderBookMapColumn day = OrderBookMapColumn.Combine(
            [FiveMinutes(midnight.AddHours(23).AddMinutes(55), samples: 300, askFrom: 5476, 100)],
            MapInterval.OneDay,
            midnight)!;

        Assert.Multiple(() =>
        {
            Assert.That(day.Interval, Is.EqualTo(MapInterval.OneDay));
            Assert.That(day.Time, Is.EqualTo(midnight));
        });
    }

    [Test]
    public void A_period_without_columns_has_no_column()
    {
        Assert.That(OrderBookMapColumn.Combine([], MapInterval.OneHour, Hour), Is.Null);
    }
}