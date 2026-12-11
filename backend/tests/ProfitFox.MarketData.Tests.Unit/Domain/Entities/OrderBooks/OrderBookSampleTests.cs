using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.OrderBooks;

/// <summary>
///     The values a sample of a book tells: spread, depth by band, reach of a side not visible whole and slippage.
/// </summary>
[TestFixture]
public class OrderBookSampleTests
{
    private static readonly DateTimeOffset Second = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 9, minute: 0, second: 0, TimeSpan.Zero);

    private static OrderBookLevel[] Levels(params (decimal Price, decimal Size)[] levels)
    {
        return [.. levels.Select(level => new OrderBookLevel(level.Price, level.Size))];
    }

    private static OrderBookSample Sample(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        var book = OrderBook.Create(depth: 1000);
        book.Snapshot(bids, asks);

        return book.Sample(Second)!;
    }

    [Test]
    public void A_buy_that_eats_two_levels_pays_the_average_of_them_over_the_mid()
    {
        OrderBookSample sample = Sample(Levels((99.9m, 100m)), Levels((100.1m, 4.995m), (100.3m, 10m)));

        Assert.That(sample.BuySlippage, Is.EqualTo(0.0020m).Within(0.00005m));
    }

    [Test]
    public void A_dense_side_reaches_as_far_as_its_last_level_and_has_no_depth_in_the_bands_wider()
    {
        // 1000 buy orders from 99.99 to 99.79 around the mid of 100.
        OrderBookLevel[] bids =
        [
            new OrderBookLevel(price: 99.99m, size: 1m),
            .. Enumerable.Range(start: 0, count: 998).Select(level => new OrderBookLevel(99.98m - level * 0.0001m, size: 1m)),
            new OrderBookLevel(price: 99.79m, size: 1m)
        ];

        OrderBookSample sample = Sample(bids, Levels((100.01m, 1m)));

        Assert.Multiple(() =>
        {
            Assert.That(sample.BidReach, Is.EqualTo(0.0021m));
            Assert.That(sample.Bands.Select(band => band.Bid), Is.All.Null);
            Assert.That(sample.AskReach, Is.Null);
        });
    }

    [Test]
    public void A_sample_tells_the_spread_as_the_gap_of_the_best_prices_over_the_mid()
    {
        OrderBookSample sample = Sample(Levels((99.9m, 10m)), Levels((100.1m, 4m)));

        Assert.That(sample.Spread, Is.EqualTo(0.002m));
    }

    [Test]
    public void A_sell_that_eats_two_levels_gets_the_average_of_them_under_the_mid()
    {
        OrderBookSample sample = Sample(Levels((99.9m, 5.005m), (99.7m, 10m)), Levels((100.1m, 100m)));

        Assert.That(sample.SellSlippage, Is.EqualTo(0.0020m).Within(0.00005m));
    }

    [Test]
    public void A_side_visible_whole_has_no_reach_and_a_depth_in_every_band()
    {
        // 400 buy orders, the farthest 12 % from the mid of 100.
        OrderBookLevel[] bids = [.. Enumerable.Range(start: 0, count: 400).Select(level => new OrderBookLevel(99.99m - level * 0.03m, size: 1m))];

        OrderBookSample sample = Sample(bids, Levels((100.01m, 1m)));

        Assert.Multiple(() =>
        {
            Assert.That(sample.BidReach, Is.Null);
            Assert.That(sample.Bands, Has.Count.EqualTo(5));
            Assert.That(sample.Bands.Select(band => band.Bid), Has.None.Null);
        });
    }

    [Test]
    public void A_thin_side_gives_no_slippage()
    {
        OrderBookSample sample = Sample(Levels((99.9m, 100m)), Levels((100.1m, 4m), (100.2m, 2.3876m)));

        Assert.Multiple(() =>
        {
            Assert.That(sample.BuySlippage, Is.Null);
            Assert.That(sample.SellSlippage, Is.Not.Null);
        });
    }

    [Test]
    public void The_depth_of_a_side_in_a_band_sums_price_times_size_up_to_the_edge_of_the_band_included()
    {
        OrderBookSample sample = Sample(Levels((99.9m, 10m), (99.5m, 4m), (98m, 20m)), Levels((100.1m, 4m)));

        Assert.Multiple(() =>
        {
            Assert.That(sample.Bands.Select(band => band.Percent), Is.EqualTo(new[] { 0.25m, 0.5m, 1m, 2m, 5m }));
            Assert.That(sample.Bands.Select(band => band.Bid), Is.EqualTo(new decimal?[] { 999m, 1397m, 1397m, 3357m, 3357m }));
            Assert.That(sample.Bands.Select(band => band.Ask), Is.EqualTo(new decimal?[] { 400.4m, 400.4m, 400.4m, 400.4m, 400.4m }));
        });
    }
}