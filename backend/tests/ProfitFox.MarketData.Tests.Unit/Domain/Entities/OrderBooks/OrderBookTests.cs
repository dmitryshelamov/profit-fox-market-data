using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.OrderBooks;

[TestFixture]
public class OrderBookTests
{
    private static readonly DateTimeOffset Second = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 9, minute: 0, second: 0, TimeSpan.Zero);

    private static OrderBookLevel[] Levels(params (decimal Price, decimal Size)[] levels)
    {
        return [.. levels.Select(level => new OrderBookLevel(level.Price, level.Size))];
    }

    private static OrderBook Collected(OrderBookLevel[] bids, OrderBookLevel[] asks)
    {
        var book = OrderBook.Create(depth: 1000);
        book.Snapshot(bids, asks);

        return book;
    }

    [Test]
    public void A_book_crossed_on_two_samples_in_a_row_is_not_collected_until_a_new_snapshot()
    {
        OrderBook book = Collected(Levels((100.0m, 1m)), Levels((100.1m, 4m)));
        book.Update(Levels((100.2m, 3m)), []);

        OrderBookSample? first = book.Sample(Second);
        bool collectedAfterOne = book.IsCollected;
        OrderBookSample? second = book.Sample(Second.AddSeconds(1));
        bool collectedAfterTwo = book.IsCollected;
        bool crossed = book.IsCrossed;
        book.Snapshot(Levels((100.0m, 1m)), Levels((100.1m, 4m)));

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Null);
            Assert.That(collectedAfterOne, Is.True);
            Assert.That(second, Is.Null);
            Assert.That(collectedAfterTwo, Is.False);
            Assert.That(crossed, Is.True);
            Assert.That(book.IsCollected, Is.True);
            Assert.That(book.IsCrossed, Is.False);
            Assert.That(book.Sample(Second.AddSeconds(2))?.Bid, Is.EqualTo(100.0m));
        });
    }

    [Test]
    public void A_book_crossed_once_counts_from_zero_again_after_a_sample_that_is_not()
    {
        OrderBook book = Collected(Levels((100.0m, 1m)), Levels((100.1m, 4m)));
        book.Update(Levels((100.2m, 3m)), []);
        book.Sample(Second);
        book.Update(Levels((100.2m, 0m)), []);
        book.Sample(Second.AddSeconds(1));
        book.Update(Levels((100.2m, 3m)), []);

        book.Sample(Second.AddSeconds(2));

        Assert.That(book.IsCollected, Is.True);
    }

    [Test]
    public void A_book_lost_gives_no_sample_and_ignores_changes_until_a_new_snapshot()
    {
        OrderBook book = Collected(Levels((99.9m, 10m)), Levels((100.1m, 4m)));

        book.Lose();
        book.Update(Levels((99.8m, 7m)), []);

        Assert.Multiple(() =>
        {
            Assert.That(book.IsCollected, Is.False);
            Assert.That(book.Sample(Second), Is.Null);
            Assert.That(book.Bids, Is.EqualTo(Levels((99.9m, 10m))));
        });
    }

    [Test]
    public void A_book_whose_best_bid_is_its_best_ask_on_two_samples_in_a_row_is_crossed()
    {
        OrderBook book = Collected(Levels((100.0m, 1m)), Levels((100.1m, 4m)));
        book.Update(Levels((100.1m, 3m)), []);

        book.Sample(Second);
        book.Sample(Second.AddSeconds(1));

        Assert.Multiple(() =>
        {
            Assert.That(book.IsCollected, Is.False);
            Assert.That(book.IsCrossed, Is.True);
        });
    }

    [Test]
    public void A_book_with_no_sell_order_gives_no_sample()
    {
        OrderBook book = Collected(Levels((99.9m, 10m)), []);

        Assert.That(book.Sample(Second), Is.Null);
    }

    [Test]
    public void A_change_before_the_first_snapshot_is_not_applied()
    {
        var book = OrderBook.Create(depth: 1000);

        book.Update(Levels((99.9m, 10m)), Levels((100.1m, 4m)));

        Assert.Multiple(() =>
        {
            Assert.That(book.IsCollected, Is.False);
            Assert.That(book.Bids, Is.Empty);
            Assert.That(book.Sample(Second), Is.Null);
        });
    }

    [Test]
    public void A_change_puts_in_and_replaces_levels_after_the_snapshot()
    {
        OrderBook book = Collected(Levels((99.9m, 10m), (99.8m, 5m)), Levels((100.1m, 4m)));

        book.Update(Levels((99.8m, 7m), (99.7m, 2m)), []);

        Assert.That(book.Bids, Is.EqualTo(Levels((99.9m, 10m), (99.8m, 7m), (99.7m, 2m))));
    }

    [Test]
    public void A_level_changed_to_a_size_of_zero_is_taken_out()
    {
        OrderBook book = Collected(Levels((99.9m, 10m)), Levels((100.1m, 4m), (100.2m, 1m)));

        book.Update([], Levels((100.1m, 0m)));

        Assert.That(book.Asks, Is.EqualTo(Levels((100.2m, 1m))));
    }

    [Test]
    public void A_new_snapshot_replaces_the_whole_book()
    {
        OrderBook book = Collected(
            [.. Enumerable.Range(start: 0, count: 1000).Select(level => new OrderBookLevel(99.9m - level * 0.1m, size: 1m))],
            Levels((100.1m, 4m)));

        book.Snapshot(Levels((99.5m, 1m)), Levels((100.1m, 4m)));

        Assert.That(book.Bids, Is.EqualTo(Levels((99.5m, 1m))));
    }

    [Test]
    public void A_sample_tells_the_best_prices_and_their_mid_at_its_time()
    {
        OrderBook book = Collected(Levels((99.8m, 5m), (99.9m, 10m)), Levels((100.2m, 1m), (100.1m, 4m)));

        OrderBookSample? sample = book.Sample(Second);

        Assert.Multiple(() =>
        {
            Assert.That(sample?.Time, Is.EqualTo(Second));
            Assert.That(sample?.Bid, Is.EqualTo(99.9m));
            Assert.That(sample?.Ask, Is.EqualTo(100.1m));
            Assert.That(sample?.Mid, Is.EqualTo(100m));
        });
    }
}