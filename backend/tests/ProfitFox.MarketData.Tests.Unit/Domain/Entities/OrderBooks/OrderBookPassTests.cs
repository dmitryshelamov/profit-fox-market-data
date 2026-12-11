using System.Diagnostics;

using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.OrderBooks;

/// <summary>
///     The pass over the books once a second has to fit in the second with room to spare on the four cores of the server: the whole
///     market, 848 perpetual contracts, each with 1000 levels a side, which reach 10 % from the mid here.
/// </summary>
[TestFixture]
public class OrderBookPassTests
{
    private const int Contracts = 848;

    private const int Depth = 1000;

    private static readonly DateTimeOffset Second = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 9, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(200);

    // The whole pass of the collection must end before the next second starts.
    private static readonly TimeSpan PassPeriod = TimeSpan.FromSeconds(1);

    private static OrderBook Book(int contract)
    {
        var book = OrderBook.Create(Depth);
        decimal mid = 100m + contract;
        decimal step = mid / 10_000;
        book.Snapshot(
            Enumerable.Range(start: 1, Depth).Select(level => new OrderBookLevel(mid - level * step, size: level % 7 + 1)),
            Enumerable.Range(start: 1, Depth).Select(level => new OrderBookLevel(mid + level * step, size: level % 5 + 1)));

        return book;
    }

    private static TimeSpan Pass(OrderBook[] books, DateTimeOffset second)
    {
        var watch = Stopwatch.StartNew();
        var samples = 0;

        foreach (OrderBook book in books)
        {
            if (book.Sample(second) is not null)
            {
                samples++;
            }
        }

        watch.Stop();
        Assert.That(samples, Is.EqualTo(Contracts));

        return watch.Elapsed;
    }

    // The pass of the collection: the sample, the walls and the column of the map of every book, an hour into the collection, so the
    // threshold is there; one level of every side of each book is a wall.
    private static TimeSpan PassWithWallsAndMap(OrderBook[] books, OrderBookWalls[] walls, OrderBookMapAccumulator[] maps, DateTimeOffset second)
    {
        var watch = Stopwatch.StartNew();

        for (var book = 0; book < books.Length; book++)
        {
            OrderBookSample sample = books[book].Sample(second)!;
            walls[book].Observe(books[book], sample);
            maps[book].Add(books[book], sample);
        }

        watch.Stop();

        return watch.Elapsed;
    }

    [Test]
    public void A_pass_over_the_books_of_the_whole_market_with_their_walls_and_maps_ends_within_its_second()
    {
        var rules = new WallRules(share: 0.01m, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(300), maxPerSide: 50);
        OrderBook[] books = [.. Enumerable.Range(start: 0, Contracts).Select(Book)];
        OrderBookWalls[] walls = [.. books.Select(_ => OrderBookWalls.Create(Guid.NewGuid(), rules))];
        OrderBookMapAccumulator[] maps = [.. books.Select(_ => OrderBookMapAccumulator.Start(Guid.NewGuid(), Second))];

        foreach (OrderBook book in books)
        {
            decimal mid = book.Sample(Second)!.Mid;
            book.Update([new OrderBookLevel(mid * 0.99m, size: 100_000m)], [new OrderBookLevel(mid * 1.01m, size: 100_000m)]);
        }

        for (var second = 0; second < 3600; second += 60)
        {
            PassWithWallsAndMap(books, walls, maps, Second.AddSeconds(second));
        }

        TimeSpan fastest = Enumerable.Range(start: 1, count: 5)
            .Select(pass => PassWithWallsAndMap(books, walls, maps, Second.AddHours(1).AddSeconds(pass)))
            .Min();

        TestContext.Out.WriteLine($"A pass over {Contracts} books of {Depth} levels a side with their walls and maps took {fastest.TotalMilliseconds:F1} ms.");
        Assert.That(fastest, Is.LessThan(PassPeriod));
    }

    [Test]
    public void A_pass_an_hour_into_the_collection_ends_within_its_second_while_the_thresholds_are_computed_again()
    {
        var rules = new WallRules(share: 0.01m, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(300), maxPerSide: 50);
        OrderBook[] books = [.. Enumerable.Range(start: 0, Contracts).Select(Book)];
        OrderBookWalls[] walls = [.. books.Select(_ => OrderBookWalls.Create(Guid.NewGuid(), rules))];
        OrderBookMapAccumulator[] maps = [.. books.Select(_ => OrderBookMapAccumulator.Start(Guid.NewGuid(), Second))];

        // An hour of samples a second, of a book of two levels worth as much as the full one, so the hour fills fast and the threshold is
        // the one of the full book.
        for (var contract = 0; contract < Contracts; contract++)
        {
            OrderBookSample full = books[contract].Sample(Second)!;
            var small = OrderBook.Create(Depth);
            small.Snapshot(
                [new OrderBookLevel(full.Bid, full.Turnover / 2 / full.Bid)],
                [new OrderBookLevel(full.Ask, full.Turnover / 2 / full.Ask)]);

            for (var second = 0; second < 3600; second++)
            {
                walls[contract].Observe(small, small.Sample(Second.AddSeconds(second))!);
            }
        }

        // The next minute of full books: every threshold is computed again within it.
        TimeSpan slowest = Enumerable.Range(start: 0, count: 60)
            .Select(pass => PassWithWallsAndMap(books, walls, maps, Second.AddHours(1).AddSeconds(pass)))
            .Max();

        TestContext.Out.WriteLine($"The slowest pass of the minute after an hour of samples a second took {slowest.TotalMilliseconds:F1} ms.");
        Assert.That(slowest, Is.LessThan(PassPeriod));
    }

    [Test]
    public void A_pass_over_the_books_of_the_whole_market_takes_less_than_200_milliseconds()
    {
        OrderBook[] books = [.. Enumerable.Range(start: 0, Contracts).Select(Book)];
        Pass(books, Second);

        // The fastest of five passes: the time of the code, not of a pause of the collector or of the machine.
        TimeSpan fastest = Enumerable.Range(start: 1, count: 5).Select(pass => Pass(books, Second.AddSeconds(pass))).Min();

        TestContext.Out.WriteLine($"A pass over {Contracts} books of {Depth} levels a side took {fastest.TotalMilliseconds:F1} ms.");
        Assert.That(fastest, Is.LessThan(Budget));
    }
}