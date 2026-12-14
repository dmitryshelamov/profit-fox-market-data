using NSubstitute;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

using static ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices.TradePriceReadFixture;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

[TestFixture]
public class GetTradeProfileQueryHandlerTests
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

    private static readonly DateTimeOffset Yesterday = Midnight.AddDays(-1);

    private TradePriceReadFixture _reads = null!;

    private Task<TradeProfileInternal> ReadAsync(DateTimeOffset from, DateTimeOffset to, decimal step)
    {
        return _reads.ReadAsync(new GetTradeProfileQuery(Sol.Id, new ProfileWindow(from, to, step)));
    }

    // A day of trades as the stream leaves it: minutes in three hours, the hours and the day built.
    private async Task DayAsync()
    {
        await _reads.MinuteAsync(Sol, Yesterday.AddHours(10).AddMinutes(16), Bought(price: 58.00m, volume: 1m));
        await _reads.MinuteAsync(Sol, Yesterday.AddHours(10).AddMinutes(17), Bought(price: 58.10m, volume: 2m), Sold(price: 58.30m, volume: 1m));
        await _reads.MinuteAsync(Sol, Yesterday.AddHours(14), Bought(price: 58.20m, volume: 4m));
        await _reads.MinuteAsync(Sol, Yesterday.AddHours(18).AddMinutes(42), Sold(price: 58.40m, volume: 3m));
        await _reads.MinuteAsync(Sol, Yesterday.AddHours(18).AddMinutes(43), Sold(price: 58.60m, volume: 5m));

        for (var hour = 0; hour < 24; hour++)
        {
            await _reads.BuildAsync(TradePricePeriod.Hour, Yesterday.AddHours(hour));
        }

        await _reads.BuildAsync(TradePricePeriod.Day, Yesterday);
    }

    [Test]
    public async Task A_day_has_the_trades_of_the_day_by_rows_of_the_step_and_a_covered_share_of_one_when_every_minute_is_covered()
    {
        await DayAsync();
        await _reads.CoverAsync(Sol, Yesterday, Midnight);

        TradeProfileInternal profile = await ReadAsync(Yesterday, Midnight, step: 0.25m);

        Assert.Multiple(() =>
        {
            Assert.That(profile.CoveredShare, Is.EqualTo(1m));
            Assert.That(
                profile.Rows,
                Is.EqualTo(
                    new[]
                    {
                        new TradePriceRowInternal(Price: 58.00m, BuyVolume: 7m, SellVolume: 0m, BuyCount: 3, SellCount: 0),
                        new TradePriceRowInternal(Price: 58.25m, BuyVolume: 0m, SellVolume: 4m, BuyCount: 0, SellCount: 2),
                        new TradePriceRowInternal(Price: 58.50m, BuyVolume: 0m, SellVolume: 5m, BuyCount: 0, SellCount: 1)
                    }));
        });
    }

    [Test]
    public async Task A_period_not_on_whole_hours_has_exactly_the_trades_of_its_minutes()
    {
        await DayAsync();

        TradeProfileInternal profile = await ReadAsync(Yesterday.AddHours(10).AddMinutes(17), Yesterday.AddHours(18).AddMinutes(43), step: 0.1m);

        Assert.That(
            profile.Rows,
            Is.EqualTo(
                new[]
                {
                    new TradePriceRowInternal(Price: 58.10m, BuyVolume: 2m, SellVolume: 0m, BuyCount: 1, SellCount: 0),
                    new TradePriceRowInternal(Price: 58.20m, BuyVolume: 4m, SellVolume: 0m, BuyCount: 1, SellCount: 0),
                    new TradePriceRowInternal(Price: 58.30m, BuyVolume: 0m, SellVolume: 1m, BuyCount: 0, SellCount: 1),
                    new TradePriceRowInternal(Price: 58.40m, BuyVolume: 0m, SellVolume: 3m, BuyCount: 0, SellCount: 1)
                }));
    }

    [Test]
    public async Task A_period_with_half_of_its_minutes_covered_has_a_covered_share_of_a_half()
    {
        await _reads.CoverAsync(Sol, Yesterday.AddHours(10), Yesterday.AddHours(10).AddMinutes(5));

        TradeProfileInternal profile = await ReadAsync(Yesterday.AddHours(10), Yesterday.AddHours(10).AddMinutes(10), step: 1m);

        Assert.That(profile.CoveredShare, Is.EqualTo(0.5m));
    }

    [Test]
    public async Task A_minute_stored_and_still_in_memory_counts_once()
    {
        var saved = new TradePriceMinute(Sol.Id, Now.AddMinutes(-1), [Bought(price: 58m, volume: 2m)]);
        await _reads.MinuteAsync(Sol, saved.Time, saved.Rows[0]);
        _reads.Live.UnsavedMinutes(Sol.Id).Returns([saved]);

        TradeProfileInternal profile = await ReadAsync(Now.AddHours(-1), Now.AddHours(1), step: 1m);

        Assert.That(profile.Rows.Single().BuyVolume, Is.EqualTo(2m));
    }

    [Test]
    public async Task A_step_that_would_give_more_than_2000_rows_is_refused()
    {
        TradePriceRow[] rows = [.. Enumerable.Range(start: 0, count: 3001).Select(dollar => Bought(price: 90_000m + dollar, volume: 0.01m))];
        await _reads.MinuteAsync(Btc, Yesterday.AddHours(9), rows);

        Assert.ThrowsAsync<QueryRefusedException>(() =>
            _reads.ReadAsync(new GetTradeProfileQuery(Btc.Id, new ProfileWindow(Yesterday, Midnight, step: 0.1m))));
    }

    [Test]
    public async Task The_minutes_not_stored_yet_are_in_the_profile()
    {
        await _reads.MinuteAsync(Sol, Now.AddMinutes(-3), Bought(price: 58m, volume: 1m));
        _reads.Live.UnsavedMinutes(Sol.Id).Returns([new TradePriceMinute(Sol.Id, Now.AddMinutes(-1), [Bought(price: 58m, volume: 2m)])]);

        TradeProfileInternal profile = await ReadAsync(Now.AddHours(-1), Now.AddHours(1), step: 1m);

        Assert.That(profile.Rows, Is.EqualTo(new[] { new TradePriceRowInternal(Price: 58m, BuyVolume: 3m, SellVolume: 0m, BuyCount: 2, SellCount: 0) }));
    }

    [Test]
    public async Task The_profile_of_a_day_is_the_sum_of_the_rows_of_the_footprint_of_its_candles_at_the_same_step()
    {
        await DayAsync();

        TradeProfileInternal profile = await ReadAsync(Yesterday, Midnight, step: 0.05m);
        FootprintInternal footprint = await _reads.ReadAsync(
            new GetFootprintQuery(Sol.Id, new FootprintWindow(CandleInterval.OneHour, step: 0.05m, before: Midnight, limit: 24)));

        TradePriceRowInternal[] summed =
        [
            .. footprint.Candles.SelectMany(candle => candle.Rows)
                .GroupBy(row => row.Price)
                .OrderBy(rows => rows.Key)
                .Select(rows => new TradePriceRowInternal(
                    rows.Key,
                    rows.Sum(row => row.BuyVolume),
                    rows.Sum(row => row.SellVolume),
                    rows.Sum(row => row.BuyCount),
                    rows.Sum(row => row.SellCount)))
        ];
        Assert.That(profile.Rows, Is.EqualTo(summed));
    }
}