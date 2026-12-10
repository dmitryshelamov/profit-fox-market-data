using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Contracts.Candles;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Domain.Entities.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.Candles;

[TestFixture]
public class GetCandlesQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Linear], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 11, day: 2, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Linear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private Task<CandlesInternal> TwoHoursAsync()
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetCandlesQuery(Linear.Id, new CandleWindow(CandleInterval.OneHour, Hour, Hour.AddHours(2))), CancellationToken.None);
    }

    [Test]
    public async Task A_candle_with_a_minute_whose_buy_volume_is_not_known_has_none()
    {
        // Both hours have two minutes; a minute of the second one came from a source that tells no sides of the trades.
        var series = CandleSeries.Create(Linear.Id);
        series.Cover(
            new MinuteRange(Hour, Hour.AddHours(2)),
            [
                new Candle(Hour, open: 5m, high: 6m, low: 4m, close: 5m, volume: 4m, turnover: 20m, buyVolume: 3m),
                new Candle(Hour.AddMinutes(1), open: 5m, high: 6m, low: 4m, close: 5m, volume: 2m, turnover: 10m, buyVolume: 0m),
                new Candle(Hour.AddMinutes(60), open: 5m, high: 6m, low: 4m, close: 5m, volume: 4m, turnover: 20m, buyVolume: 3m),
                new Candle(Hour.AddMinutes(61), open: 5m, high: 6m, low: 4m, close: 5m, volume: 2m, turnover: 10m)
            ]);
        await _scope.ServiceProvider.GetRequiredService<ICandleSeriesRepository>().SaveAsync(series, CancellationToken.None);

        CandlesInternal candles = await TwoHoursAsync();

        Assert.That(candles.Candles.Select(candle => candle.BuyVolume), Is.EqualTo(new decimal?[] { 3m, null }));
    }

    private async Task<CandleInternal[]> ReadAsync(Instrument instrument, CandleInterval interval, DateTimeOffset from, DateTimeOffset to, params Candle[] minutes)
    {
        var series = CandleSeries.Create(instrument.Id);
        series.Cover(new MinuteRange(from, to), minutes);
        await _scope.ServiceProvider.GetRequiredService<ICandleSeriesRepository>().SaveAsync(series, CancellationToken.None);

        CandlesInternal candles = await _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetCandlesQuery(instrument.Id, new CandleWindow(interval, from, to)), CancellationToken.None);

        return [.. candles.Candles];
    }

    private static Candle Minute(DateTimeOffset openTime, decimal volume, decimal? buyVolume)
    {
        return new Candle(openTime, open: 5m, high: 6m, low: 4m, close: 5m, volume: volume, turnover: volume * 5m, buyVolume: buyVolume);
    }

    private static (decimal Volume, decimal? BuyVolume, decimal SidedVolume, decimal SidedBuyVolume) Sides(CandleInternal candle)
    {
        return (candle.Volume, candle.BuyVolume, candle.SidedVolume, candle.SidedBuyVolume);
    }

    [Test]
    public async Task A_heavy_minute_without_sides_leaves_the_buy_volume_of_its_hour_unknown_and_out_of_the_sided_volume()
    {
        CandleInternal[] candles = await ReadAsync(
            Linear,
            CandleInterval.OneHour,
            Hour,
            Hour.AddHours(1),
            Minute(Hour.AddMinutes(29), volume: 6m, buyVolume: 2m),
            Minute(Hour.AddMinutes(30), volume: 3m, buyVolume: null),
            Minute(Hour.AddMinutes(31), volume: 1m, buyVolume: 1m));

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (10m, null, 7m, 3m) }));
    }

    [Test]
    public async Task A_minute_of_an_hour_without_sides_keeps_the_buy_volume_unknown_and_the_others_sided()
    {
        CandleInternal[] candles = await ReadAsync(
            Linear,
            CandleInterval.OneHour,
            Hour,
            Hour.AddHours(1),
            Minute(Hour, volume: 4m, buyVolume: 3m),
            Minute(Hour.AddMinutes(1), volume: 2m, buyVolume: null));

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (6m, null, 4m, 3m) }));
    }

    [Test]
    public async Task An_hour_all_of_whose_minutes_have_sides_is_sided_in_full()
    {
        CandleInternal[] candles = await ReadAsync(
            Linear,
            CandleInterval.OneHour,
            Hour,
            Hour.AddHours(1),
            Minute(Hour, volume: 1m, buyVolume: 0.25m),
            Minute(Hour.AddMinutes(1), volume: 2m, buyVolume: 1.5m));

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (3m, 1.75m, 3m, 1.75m) }));
    }

    [Test]
    public async Task A_day_of_a_share_none_of_whose_minutes_has_sides_has_nothing_sided()
    {
        Instrument share = InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate());
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([share], CancellationToken.None);
        DateTimeOffset day = Hour.AddHours(-10);

        CandleInternal[] candles = await ReadAsync(
            share,
            CandleInterval.OneDay,
            day,
            day.AddDays(1),
            Minute(Hour, volume: 120m, buyVolume: null),
            Minute(Hour.AddMinutes(1), volume: 80m, buyVolume: null));

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (200m, null, 0m, 0m) }));
    }

    [Test]
    public async Task A_minute_is_sided_in_full_or_not_at_all()
    {
        CandleInternal[] candles = await ReadAsync(
            Linear,
            CandleInterval.OneMinute,
            Hour,
            Hour.AddMinutes(2),
            Minute(Hour, volume: 4m, buyVolume: 3m),
            Minute(Hour.AddMinutes(1), volume: 2m, buyVolume: null));

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (4m, 3m, 4m, 3m), (2m, null, 0m, 0m) }));
    }

    [Test]
    public async Task Minutes_without_trades_have_nothing_sided()
    {
        CandleInternal[] candles = await ReadAsync(
            Linear,
            CandleInterval.FiveMinutes,
            Hour,
            Hour.AddMinutes(5),
            [.. Enumerable.Range(0, 5).Select(minute => Minute(Hour.AddMinutes(minute), volume: 0m, buyVolume: 0m))]);

        Assert.That(candles.Select(Sides), Is.EqualTo(new (decimal, decimal?, decimal, decimal)[] { (0m, 0m, 0m, 0m) }));
    }

    [Test]
    public async Task A_candle_with_minutes_storage_does_not_hold_is_left_out()
    {
        // The second hour is covered only up to its 30th minute, though it has a stored minute.
        var series = CandleSeries.Create(Linear.Id);
        series.Cover(
            new MinuteRange(Hour, Hour.AddMinutes(90)),
            [
                new Candle(Hour, open: 5m, high: 6m, low: 4m, close: 5m, volume: 1m, turnover: 5m),
                new Candle(Hour.AddMinutes(61), open: 5m, high: 6m, low: 4m, close: 5m, volume: 1m, turnover: 5m)
            ]);
        await _scope.ServiceProvider.GetRequiredService<ICandleSeriesRepository>().SaveAsync(series, CancellationToken.None);

        CandlesInternal candles = await TwoHoursAsync();

        Assert.Multiple(() =>
        {
            Assert.That(candles.Candles.Select(candle => candle.OpenTime), Is.EqualTo(new[] { Hour }));
            Assert.That(candles.Covered, Is.EqualTo(new[] { new MinuteRangeInternal(Hour, Hour.AddMinutes(90)) }));
            Assert.That(candles.Loading, Is.False);
        });
    }

    [Test]
    public async Task An_instrument_none_of_whose_minutes_is_loaded_has_no_candles_and_nothing_covered()
    {
        CandlesInternal candles = await TwoHoursAsync();

        Assert.Multiple(() =>
        {
            Assert.That(candles.Candles, Is.Empty);
            Assert.That(candles.Covered, Is.Empty);
        });
    }
}