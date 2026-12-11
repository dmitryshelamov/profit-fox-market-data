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