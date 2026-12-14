using NSubstitute;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

using static ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices.TradePriceReadFixture;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

[TestFixture]
public class GetFootprintQueryHandlerTests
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

    private static readonly DateTimeOffset Hour = Midnight.AddHours(14);

    private TradePriceReadFixture _reads = null!;

    private async Task<IReadOnlyList<FootprintCandleInternal>> ReadAsync(
        CandleInterval interval,
        decimal? step,
        DateTimeOffset? before = null,
        int? limit = null,
        Instrument? instrument = null)
    {
        FootprintInternal footprint = await _reads.ReadAsync(new GetFootprintQuery((instrument ?? Sol).Id, new FootprintWindow(interval, step, before, limit)));

        return footprint.Candles;
    }

    [Test]
    public async Task A_candle_of_15m_with_a_step_of_005_has_its_rows_at_multiples_of_the_step_by_ascending_price()
    {
        await _reads.MinuteAsync(Sol, Hour, Bought(price: 58.10m, volume: 1m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(5), Sold(price: 58.12m, volume: 2m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(10), Bought(price: 58.16m, volume: 3m));

        FootprintCandleInternal candle = (await ReadAsync(CandleInterval.FifteenMinutes, step: 0.05m, before: Hour.AddMinutes(15))).Single();

        Assert.That(
            candle,
            Is.EqualTo(new FootprintCandleInternal(Hour, Covered: false, BuyVolume: 4m, SellVolume: 2m, BuyCount: 2, SellCount: 1, candle.Rows)));
        Assert.That(
            candle.Rows,
            Is.EqualTo(
                new[]
                {
                    new TradePriceRowInternal(Price: 58.10m, BuyVolume: 1m, SellVolume: 2m, BuyCount: 1, SellCount: 1),
                    new TradePriceRowInternal(Price: 58.15m, BuyVolume: 3m, SellVolume: 0m, BuyCount: 1, SellCount: 0)
                }));
    }

    [Test]
    public async Task A_candle_with_a_minute_not_covered_is_not_covered_and_has_the_rows_collected()
    {
        await _reads.MinuteAsync(Sol, Hour, Bought(price: 58.10m, volume: 1m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(10), Bought(price: 58.20m, volume: 1m));
        await _reads.CoverAsync(Sol, Hour, Hour.AddMinutes(5));
        await _reads.CoverAsync(Sol, Hour.AddMinutes(6), Hour.AddMinutes(30));

        IReadOnlyList<FootprintCandleInternal> candles = await ReadAsync(CandleInterval.FifteenMinutes, step: 0.1m, before: Hour.AddMinutes(30));

        Assert.Multiple(() =>
        {
            Assert.That(candles.Single().Covered, Is.False);
            Assert.That(candles.Single().Rows.Select(row => row.Price), Is.EqualTo(new[] { 58.1m, 58.2m }));
        });
    }

    [Test]
    public async Task A_candle_whose_minutes_are_all_covered_is_covered()
    {
        await _reads.MinuteAsync(Sol, Hour, Bought(price: 58.10m, volume: 1m));
        await _reads.CoverAsync(Sol, Hour.AddMinutes(-5), Hour.AddMinutes(15));

        Assert.That((await ReadAsync(CandleInterval.FifteenMinutes, step: null, before: Hour.AddMinutes(15))).Single().Covered, Is.True);
    }

    [Test]
    public async Task A_day_candle_takes_a_built_day_from_its_days_and_a_day_not_built_from_its_hours_and_minutes()
    {
        await _reads.MinuteAsync(Sol, Midnight.AddDays(-1).AddHours(9), Bought(price: 58m, volume: 1m));
        await _reads.BuildAsync(TradePricePeriod.Hour, Midnight.AddDays(-1).AddHours(9));
        await _reads.BuildAsync(TradePricePeriod.Day, Midnight.AddDays(-1));

        // A row stored after the day was built is not read: the day tells it.
        await _reads.MinuteAsync(Sol, Midnight.AddDays(-1).AddHours(10), Bought(price: 58m, volume: 100m));
        await _reads.MinuteAsync(Sol, Midnight.AddHours(9), Bought(price: 59m, volume: 2m));
        await _reads.BuildAsync(TradePricePeriod.Hour, Midnight.AddHours(9));
        await _reads.MinuteAsync(Sol, Midnight.AddHours(10), Bought(price: 59m, volume: 3m));

        IReadOnlyList<FootprintCandleInternal> candles = await ReadAsync(CandleInterval.OneDay, step: 1m, before: Midnight.AddDays(1));

        Assert.That(
            candles.Select(candle => (candle.Time, candle.BuyVolume)),
            Is.EqualTo(new[] { (Midnight, 5m), (Midnight.AddDays(-1), 1m) }));
    }

    [Test]
    public async Task A_share_has_no_candles()
    {
        Assert.That(await ReadAsync(CandleInterval.OneHour, step: 1m, instrument: Share), Is.Empty);
    }

    [Test]
    public async Task A_step_that_would_give_a_candle_more_than_2000_rows_is_refused()
    {
        // A day of BTCUSDT that ranged 3000: at a step of 0.1, 30 000 rows.
        TradePriceRow[] rows = [.. Enumerable.Range(start: 0, count: 3001).Select(dollar => Bought(price: 90_000m + dollar, volume: 0.01m))];
        await _reads.MinuteAsync(Btc, Midnight.AddHours(9), rows);

        Assert.ThrowsAsync<QueryRefusedException>(() => ReadAsync(CandleInterval.OneDay, step: 0.1m, before: Midnight.AddDays(1), instrument: Btc));
    }

    [Test]
    public async Task A_minute_stored_and_still_in_memory_counts_once()
    {
        // The save of 14:31 was stored, and the collection has not let it go yet.
        var saved = new TradePriceMinute(Sol.Id, Hour.AddMinutes(31), [Bought(price: 58.10m, volume: 2m)]);
        await _reads.MinuteAsync(Sol, saved.Time, saved.Rows[0]);
        _reads.Live.UnsavedMinutes(Sol.Id).Returns([saved]);

        FootprintCandleInternal candle = (await ReadAsync(CandleInterval.FifteenMinutes, step: 0.1m)).Single();

        Assert.That(candle.BuyVolume, Is.EqualTo(2m));
    }

    [Test]
    public async Task An_hour_candle_takes_a_built_hour_from_its_hours_and_an_hour_not_built_from_its_minutes()
    {
        await _reads.MinuteAsync(Sol, Hour.AddHours(-2), Bought(price: 58m, volume: 1m));
        await _reads.BuildAsync(TradePricePeriod.Hour, Hour.AddHours(-2));

        // A row stored after the hour was built is not read: the hour tells it.
        await _reads.MinuteAsync(Sol, Hour.AddHours(-2).AddMinutes(30), Bought(price: 58m, volume: 100m));
        await _reads.MinuteAsync(Sol, Hour.AddHours(-1), Sold(price: 58m, volume: 2m));

        IReadOnlyList<FootprintCandleInternal> candles = await ReadAsync(CandleInterval.OneHour, step: null, before: Hour);

        Assert.That(
            candles,
            Is.EqualTo(
                new[]
                {
                    new FootprintCandleInternal(Hour.AddHours(-1), Covered: false, BuyVolume: 0m, SellVolume: 2m, BuyCount: 0, SellCount: 1, candles[0].Rows),
                    new FootprintCandleInternal(Hour.AddHours(-2), Covered: false, BuyVolume: 1m, SellVolume: 0m, BuyCount: 1, SellCount: 0, candles[1].Rows)
                }));
        Assert.That(candles.SelectMany(candle => candle.Rows), Is.Empty);
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.ThrowsAsync<InstrumentNotFoundException>(() =>
            _reads.ReadAsync(new GetFootprintQuery(Guid.NewGuid(), new FootprintWindow(CandleInterval.OneHour, step: 1m, before: null, limit: null))));
    }

    [Test]
    public async Task Candles_before_a_time_are_the_newest_that_open_before_it_at_most_the_limit_and_one_without_trades_is_not_told()
    {
        await _reads.MinuteAsync(Sol, Hour, Bought(price: 58m, volume: 1m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(5), Bought(price: 58m, volume: 2m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(15), Bought(price: 58m, volume: 3m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(20), Bought(price: 58m, volume: 4m));

        IReadOnlyList<FootprintCandleInternal> candles = await ReadAsync(CandleInterval.FiveMinutes, step: null, before: Hour.AddMinutes(20), limit: 3);

        Assert.That(candles.Select(candle => (candle.Time, candle.BuyVolume)), Is.EqualTo(new[] { (Hour.AddMinutes(15), 3m), (Hour.AddMinutes(5), 2m) }));
    }

    [Test]
    public async Task The_candle_that_goes_on_comes_first_with_the_minutes_not_stored_yet_and_is_not_covered()
    {
        // 14:32:05: the minute of 14:30 is stored, the ones of 14:31 and 14:32 are not yet.
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(30), Bought(price: 58.10m, volume: 1m));
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(20), Bought(price: 58.00m, volume: 5m));
        await _reads.CoverAsync(Sol, Hour, Hour.AddMinutes(31));
        _reads.Live.UnsavedMinutes(Sol.Id)
            .Returns(
                [
                    new TradePriceMinute(Sol.Id, Hour.AddMinutes(31), [Bought(price: 58.12m, volume: 2m)]),
                    new TradePriceMinute(Sol.Id, Hour.AddMinutes(32), [Sold(price: 58.20m, volume: 3m)])
                ]);

        IReadOnlyList<FootprintCandleInternal> candles = await ReadAsync(CandleInterval.FifteenMinutes, step: 0.1m);

        Assert.That(
            candles.Select(candle => (candle.Time, candle.Covered, candle.BuyVolume, candle.SellVolume, candle.Rows.Count)),
            Is.EqualTo(new[] { (Hour.AddMinutes(30), false, 3m, 3m, 2), (Hour.AddMinutes(15), true, 5m, 0m, 1) }));
    }

    [Test]
    public async Task Without_a_step_the_candles_have_their_sums_and_counts_and_no_rows()
    {
        await _reads.MinuteAsync(Sol, Hour.AddMinutes(5), Bought(price: 58m, volume: 2m, count: 3), Sold(price: 58.5m, volume: 1.5m, count: 2));

        FootprintCandleInternal candle = (await ReadAsync(CandleInterval.OneHour, step: null, before: Hour.AddHours(1))).Single();

        Assert.Multiple(() =>
        {
            Assert.That((candle.BuyCount, candle.SellCount, candle.BuyVolume, candle.SellVolume), Is.EqualTo((3, 2, 2m, 1.5m)));
            Assert.That(candle.Rows, Is.Empty);
        });
    }
}