using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

using static ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices.TradePriceReadFixture;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

[TestFixture]
public class GetLargeTradesQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        _reads = await TradePriceReadFixture.CreateAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _reads.DisposeAsync();
    }

    private static readonly DateTimeOffset Time = Midnight.AddHours(14).AddMinutes(35).AddSeconds(2).AddMilliseconds(120);

    private TradePriceReadFixture _reads = null!;

    private Task<LargeTradesInternal> ReadAsync(
        decimal minTurnover = 25_000m,
        TradeSide? side = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        LargeTradeCursor? before = null,
        LargeTradeCursor? after = null,
        int? limit = null,
        int? top = null)
    {
        return _reads.ReadAsync(new GetLargeTradesQuery(Sol.Id, new LargeTradeWindow(minTurnover, side, from, to, before, after, limit, top)));
    }

    [Test]
    public async Task A_page_of_the_history_is_the_newest_orders_and_its_cursor_points_at_the_next_one()
    {
        // 5 108 orders of 25 000 and more, a second apart, among smaller ones.
        LargeTrade[] large =
            [.. Enumerable.Range(start: 0, count: 5108).Select(order => Large(Midnight.AddSeconds(order * 10), TradeSide.Buy, turnover: 25_000m + order))];
        LargeTrade[] small =
            [.. Enumerable.Range(start: 0, count: 100).Select(order => Large(Midnight.AddSeconds(order * 10 + 5), TradeSide.Sell, turnover: 12_000m))];
        await _reads.LargeAsync([.. large, .. small]);

        LargeTradesInternal first = await ReadAsync(limit: 50);
        LargeTradesInternal second = await ReadAsync(before: LargeTradeCursor.Parse(first.Next!), limit: 50);

        Assert.Multiple(() =>
        {
            Assert.That(first.Items.Select(item => item.Time), Is.EqualTo(large.Reverse().Take(50).Select(order => order.Time)));
            Assert.That(second.Items[0].Time, Is.EqualTo(large[^51].Time));
            Assert.That(first.Items[0], Is.EqualTo(new LargeTradeInternal(large[^1].Time, "Buy", Price: 50m, large[^1].Volume, large[^1].Turnover, Fills: 2)));
        });
    }

    [Test]
    public async Task A_read_after_a_cursor_gives_the_newer_orders_oldest_first()
    {
        await _reads.LargeAsync(
            Large(Time.AddSeconds(-1), TradeSide.Buy, turnover: 30_000m),
            Large(Time, TradeSide.Buy, turnover: 30_000m),
            Large(Time.AddMilliseconds(5), TradeSide.Sell, turnover: 40_000m),
            Large(Time.AddSeconds(3), TradeSide.Buy, turnover: 50_000m));

        LargeTradesInternal newer = await ReadAsync(after: new LargeTradeCursor(Time, TradeSide.Buy));

        Assert.Multiple(() =>
        {
            Assert.That(newer.Items.Select(item => item.Time), Is.EqualTo(new[] { Time.AddMilliseconds(5), Time.AddSeconds(3) }));
            Assert.That(newer.Next, Is.Not.Null);
        });
    }

    [Test]
    public async Task A_turnover_below_the_one_storage_keeps_is_refused()
    {
        await _reads.LargeAsync(Large(Time, TradeSide.Buy, turnover: 30_000m));

        Assert.ThrowsAsync<QueryRefusedException>(() => ReadAsync(minTurnover: 5_000m));
    }

    [Test]
    public async Task Orders_of_one_millisecond_are_told_apart_by_the_cursor_and_none_is_lost_or_told_twice()
    {
        await _reads.LargeAsync(
            Large(Time, TradeSide.Buy, turnover: 30_000m),
            Large(Time, TradeSide.Sell, turnover: 40_000m),
            Large(Time.AddSeconds(-1), TradeSide.Sell, turnover: 50_000m));

        LargeTradesInternal first = await ReadAsync(limit: 1);
        LargeTradesInternal second = await ReadAsync(before: LargeTradeCursor.Parse(first.Next!), limit: 1);
        LargeTradesInternal third = await ReadAsync(before: LargeTradeCursor.Parse(second.Next!), limit: 1);

        Assert.That(
            new[] { first, second, third }.SelectMany(page => page.Items).Select(item => (item.Time, item.Side)),
            Is.EqualTo(new[] { (Time, "Sell"), (Time, "Buy"), (Time.AddSeconds(-1), "Sell") }));
    }

    [Test]
    public async Task The_largest_orders_of_a_period_come_largest_first_without_a_cursor()
    {
        LargeTrade[] orders =
            [.. Enumerable.Range(start: 0, count: 600).Select(order => Large(Midnight.AddMinutes(order), TradeSide.Buy, turnover: 25_000m + order * 7 % 600))];
        await _reads.LargeAsync(orders);

        LargeTradesInternal top = await ReadAsync(from: Midnight, to: Midnight.AddDays(1), top: 500);

        Assert.Multiple(() =>
        {
            Assert.That(top.Items.Select(item => item.Turnover), Is.EqualTo(orders.Select(order => order.Turnover).OrderDescending().Take(500)));
            Assert.That(top.Next, Is.Null);
        });
    }

    [Test]
    public async Task The_orders_of_one_side_in_a_period_are_read_and_the_others_are_not()
    {
        await _reads.LargeAsync(
            Large(Time, TradeSide.Buy, turnover: 30_000m),
            Large(Time.AddSeconds(1), TradeSide.Sell, turnover: 30_000m),
            Large(Time.AddHours(1), TradeSide.Buy, turnover: 30_000m),
            Large(Time.AddSeconds(2), TradeSide.Buy, turnover: 20_000m));

        LargeTradesInternal read = await ReadAsync(side: TradeSide.Buy, from: Time, to: Time.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(read.Items.Select(item => (item.Time, item.Side)), Is.EqualTo(new[] { (Time, "Buy") }));
            Assert.That(read.Next, Is.Null);
        });
    }
}