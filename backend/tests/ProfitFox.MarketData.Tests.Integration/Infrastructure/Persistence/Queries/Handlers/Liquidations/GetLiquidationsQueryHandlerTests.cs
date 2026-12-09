using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Contracts.Liquidations;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.Liquidations;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Liquidations;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Liquidations;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.Liquidations;

[TestFixture]
public class GetLiquidationsQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _liquidations = _scope.ServiceProvider.GetRequiredService<ILiquidationRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Btc, Eth], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 11, day: 14, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private static readonly LiquidationSumInternal Nothing = new LiquidationSumInternal(Volume: 0m, Turnover: 0m, Count: 0);

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private ILiquidationRepository _liquidations = null!;

    private Task<LiquidationMinutesInternal> ReadAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, CandleInterval? interval = null)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetLiquidationsQuery(instrumentId, new PointWindow(from, to, interval)), CancellationToken.None);
    }

    private Task AddAsync(params LiquidationMinute[] minutes)
    {
        return _liquidations.AddAsync(minutes, CancellationToken.None);
    }

    private static LiquidationMinute Longs(Guid instrumentId, DateTimeOffset time, decimal volume, decimal turnover, int count)
    {
        return new LiquidationMinute(instrumentId, time, new LiquidationSum(volume, turnover, count), LiquidationSum.None);
    }

    // A stored minute of the instrument for every minute from the hour on: none heard, so each has sums of nothing and is not valid.
    private Task StoreMinutesAsync(int count)
    {
        return _liquidations.InvalidateAsync([Btc.Id], Hour, Hour.AddMinutes(count - 1), CancellationToken.None);
    }

    [Test]
    public async Task A_window_of_1000_minutes_gives_them_all_and_nothing_to_continue_from()
    {
        await StoreMinutesAsync(count: 1000);

        LiquidationMinutesInternal minutes = await ReadAsync(Btc.Id, Hour, Hour.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(minutes.Minutes, Has.Count.EqualTo(1000));
            Assert.That(minutes.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task A_window_of_more_than_1000_minutes_is_cut_and_tells_where_the_rest_starts()
    {
        await StoreMinutesAsync(count: 1001);

        LiquidationMinutesInternal first = await ReadAsync(Btc.Id, Hour, Hour.AddDays(1));
        LiquidationMinutesInternal rest = await ReadAsync(Btc.Id, first.ContinueFrom!.Value, Hour.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(first.Minutes, Has.Count.EqualTo(1000));
            Assert.That(first.Minutes[0].Time, Is.EqualTo(Hour));
            Assert.That(first.Minutes[^1].Time, Is.EqualTo(Hour.AddMinutes(999)));
            Assert.That(first.ContinueFrom, Is.EqualTo(Hour.AddMinutes(1000)));
            Assert.That(rest.Minutes, Is.EqualTo(new[] { new LiquidationMinuteInternal(Hour.AddMinutes(1000), Nothing, Nothing, IsValid: false) }));
            Assert.That(rest.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.That(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1)), Throws.InstanceOf<InstrumentNotFoundException>());
    }

    [Test]
    public async Task An_instrument_with_no_minutes_in_the_window_has_an_empty_answer()
    {
        await _liquidations.AddAsync([LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddHours(2))], CancellationToken.None);

        LiquidationMinutesInternal minutes = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(minutes.Minutes, Is.Empty);
            Assert.That(minutes.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task The_minutes_of_the_window_come_oldest_first_as_they_are_stored_each_with_its_mark()
    {
        // A minute before the window, one at its end and one of another instrument are not of it. The minutes between the stored ones
        // had no liquidation, and nothing stands in for them.
        await _liquidations.AddAsync(
            [
                new LiquidationMinute(
                    Btc.Id,
                    Hour.AddMinutes(25),
                    new LiquidationSum(volume: 0.75m, turnover: 76125.5m, count: 3),
                    new LiquidationSum(volume: 0.001m, turnover: 101.337m, count: 1)),
                LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(-1)),
                LiquidationMinuteGenerator.Generate(Btc.Id, Hour),
                LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(50)),
                LiquidationMinuteGenerator.Generate(Eth.Id, Hour.AddMinutes(5))
            ],
            CancellationToken.None);
        await _liquidations.InvalidateAsync([Btc.Id], Hour, Hour.AddMinutes(1), CancellationToken.None);

        LiquidationMinutesInternal minutes = await ReadAsync(Btc.Id, Hour, Hour.AddMinutes(50));

        Assert.Multiple(() =>
        {
            Assert.That(
                minutes.Minutes,
                Is.EqualTo(
                    new[]
                    {
                        new LiquidationMinuteInternal(Hour, new LiquidationSumInternal(Volume: 2m, Turnover: 10m, Count: 1), Nothing, IsValid: false),
                        new LiquidationMinuteInternal(Hour.AddMinutes(1), Nothing, Nothing, IsValid: false),
                        new LiquidationMinuteInternal(
                            Hour.AddMinutes(25),
                            new LiquidationSumInternal(Volume: 0.75m, Turnover: 76125.5m, Count: 3),
                            new LiquidationSumInternal(Volume: 0.001m, Turnover: 101.337m, Count: 1),
                            IsValid: true)
                    }));
            Assert.That(minutes.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_interval_gives_the_sums_of_its_minutes_at_its_start()
    {
        // Hours 14:00 and 15:00 of the scenario «Часы из минут»; a minute of another instrument is not of them.
        DateTimeOffset at14 = Hour.AddHours(4);
        await AddAsync(
            Longs(Btc.Id, at14.AddMinutes(5), volume: 0.5m, turnover: 50000m, count: 2),
            new LiquidationMinute(
                Btc.Id,
                at14.AddMinutes(30),
                new LiquidationSum(volume: 1m, turnover: 100000m, count: 1),
                new LiquidationSum(volume: 0.2m, turnover: 20500m, count: 1)),
            new LiquidationMinute(Btc.Id, at14.AddMinutes(70), LiquidationSum.None, new LiquidationSum(volume: 3m, turnover: 300000m, count: 4)),
            LiquidationMinuteGenerator.Generate(Eth.Id, at14.AddMinutes(10)));

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, at14, at14.AddHours(2), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(
                hours.Minutes,
                Is.EqualTo(
                    new[]
                    {
                        new LiquidationMinuteInternal(
                            at14,
                            new LiquidationSumInternal(Volume: 1.5m, Turnover: 150000m, Count: 3),
                            new LiquidationSumInternal(Volume: 0.2m, Turnover: 20500m, Count: 1),
                            IsValid: true),
                        new LiquidationMinuteInternal(
                            at14.AddHours(1),
                            Nothing,
                            new LiquidationSumInternal(Volume: 3m, Turnover: 300000m, Count: 4),
                            IsValid: true)
                    }));
            Assert.That(hours.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_interval_keeps_its_sums_exact()
    {
        await AddAsync(
            Longs(Btc.Id, Hour.AddMinutes(1), volume: 0.00000001m, turnover: 0.12345678m, count: 1),
            Longs(Btc.Id, Hour.AddMinutes(2), volume: 1234567.89m, turnover: 98765432.10000001m, count: 1));

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.That(hours.Minutes.Single().Longs, Is.EqualTo(new LiquidationSumInternal(Volume: 1234567.89000001m, Turnover: 98765432.22345679m, Count: 2)));
    }

    [Test]
    public async Task An_interval_without_stored_minutes_is_not_given()
    {
        await AddAsync(LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(10)), LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddHours(2)));

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(3), CandleInterval.OneHour);

        Assert.That(hours.Minutes.Select(hour => hour.Time), Is.EqualTo(new[] { Hour, Hour.AddHours(2) }));
    }

    [Test]
    public async Task A_day_by_the_hour_gives_an_hour_a_row_with_the_mark_of_the_hour()
    {
        // Liquidations in 20 hours of the day; the minute 10:07 was not heard in full.
        var day = new DateTimeOffset(year: 2026, month: 12, day: 8, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        int[] quiet = [3, 4, 5, 6];
        await AddAsync([.. Enumerable.Range(0, 24).Except(quiet).Select(hour => LiquidationMinuteGenerator.Generate(Btc.Id, day.AddHours(hour).AddMinutes(12)))]);
        await _liquidations.InvalidateAsync([Btc.Id], day.AddHours(10).AddMinutes(7), day.AddHours(10).AddMinutes(7), CancellationToken.None);

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, day, day.AddDays(1), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(hours.Minutes, Has.Count.EqualTo(20));
            Assert.That(hours.Minutes.Where(hour => !hour.IsValid).Select(hour => hour.Time), Is.EqualTo(new[] { day.AddHours(10) }));
            Assert.That(hours.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task Five_hundred_days_come_in_one_answer()
    {
        var first = new DateTimeOffset(year: 2025, month: 7, day: 27, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        await AddAsync([.. Enumerable.Range(0, 500).Select(day => LiquidationMinuteGenerator.Generate(Btc.Id, first.AddDays(day).AddHours(9)))]);

        LiquidationMinutesInternal days = await ReadAsync(Btc.Id, first, first.AddDays(500), CandleInterval.OneDay);

        Assert.Multiple(() =>
        {
            Assert.That(days.Minutes, Has.Count.EqualTo(500));
            Assert.That(days.Minutes[0].Time, Is.EqualTo(first));
            Assert.That(days.Minutes[^1].Time, Is.EqualTo(first.AddDays(499)));
            Assert.That(days.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_interval_with_a_minute_not_heard_in_full_is_not_valid_and_sums_what_was_heard()
    {
        await AddAsync(Longs(Btc.Id, Hour.AddMinutes(5), volume: 0.5m, turnover: 50000m, count: 2));
        await _liquidations.InvalidateAsync([Btc.Id], Hour.AddMinutes(41), Hour.AddMinutes(41), CancellationToken.None);

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.That(
            hours.Minutes,
            Is.EqualTo(new[] { new LiquidationMinuteInternal(Hour, new LiquidationSumInternal(Volume: 0.5m, Turnover: 50000m, Count: 2), Nothing, IsValid: false) }));
    }

    [Test]
    public async Task Minutes_without_a_row_leave_an_interval_valid()
    {
        await AddAsync(LiquidationMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(5)));

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.That(hours.Minutes.Single().IsValid, Is.True);
    }

    [Test]
    public async Task An_hour_not_heard_at_all_comes_with_sums_of_nothing_and_not_valid()
    {
        await _liquidations.InvalidateAsync([Btc.Id], Hour, Hour.AddMinutes(59), CancellationToken.None);

        LiquidationMinutesInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.That(hours.Minutes, Is.EqualTo(new[] { new LiquidationMinuteInternal(Hour, Nothing, Nothing, IsValid: false) }));
    }

    [Test]
    public async Task The_day_the_collection_began_is_not_valid_and_the_day_before_it_is_not_given()
    {
        // The collection began on 2026-11-15 at 09:00:30: the minute 09:00 is marked, and nothing is stored before it.
        var began = new DateTimeOffset(year: 2026, month: 11, day: 15, hour: 9, minute: 0, second: 0, TimeSpan.Zero);
        await _liquidations.InvalidateAsync([Btc.Id], began, began, CancellationToken.None);
        await AddAsync(LiquidationMinuteGenerator.Generate(Btc.Id, began.AddMinutes(30)));

        DateTimeOffset day = began.AddHours(-9);

        LiquidationMinutesInternal days = await ReadAsync(Btc.Id, day.AddDays(-1), day.AddDays(1), CandleInterval.OneDay);

        Assert.That(days.Minutes.Select(row => (row.Time, row.IsValid)), Is.EqualTo(new[] { (day, false) }));
    }

    [Test]
    public async Task The_interval_that_goes_on_gives_what_is_stored_so_far_and_grows_with_what_is_added()
    {
        // It is 15:20; the hour 15:00 has two minutes so far, then a long of 10000 is saved in 15:21.
        DateTimeOffset at15 = Hour.AddHours(5);
        await AddAsync(
            Longs(Btc.Id, at15.AddMinutes(2), volume: 1m, turnover: 30000m, count: 1),
            Longs(Btc.Id, at15.AddMinutes(19), volume: 2m, turnover: 60000m, count: 2));

        LiquidationMinutesInternal before = await ReadAsync(Btc.Id, at15.AddHours(-1), at15.AddHours(1), CandleInterval.OneHour);
        await AddAsync(Longs(Btc.Id, at15.AddMinutes(21), volume: 0.5m, turnover: 10000m, count: 1));
        LiquidationMinutesInternal after = await ReadAsync(Btc.Id, at15.AddHours(-1), at15.AddHours(1), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(
                before.Minutes,
                Is.EqualTo(new[] { new LiquidationMinuteInternal(at15, new LiquidationSumInternal(Volume: 3m, Turnover: 90000m, Count: 3), Nothing, IsValid: true) }));
            Assert.That(after.Minutes.Single().Longs.Turnover, Is.EqualTo(100000m));
        });
    }

    [Test]
    public async Task A_window_of_more_than_1000_intervals_is_cut_and_tells_the_start_of_the_first_interval_left_out()
    {
        // 1008 intervals of five minutes; the first 1001 have a minute each, the last seven none.
        var from = new DateTimeOffset(year: 2026, month: 11, day: 28, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        DateTimeOffset to = from.AddDays(3).AddHours(12);
        await AddAsync([.. Enumerable.Range(0, 1001).Select(interval => LiquidationMinuteGenerator.Generate(Btc.Id, from.AddMinutes(interval * 5 + 3)))]);

        LiquidationMinutesInternal first = await ReadAsync(Btc.Id, from, to, CandleInterval.FiveMinutes);
        LiquidationMinutesInternal rest = await ReadAsync(Btc.Id, first.ContinueFrom!.Value, to, CandleInterval.FiveMinutes);

        Assert.Multiple(() =>
        {
            Assert.That(first.Minutes, Has.Count.EqualTo(1000));
            Assert.That(first.Minutes[0].Time, Is.EqualTo(from));
            Assert.That(first.Minutes[^1].Time, Is.EqualTo(new DateTimeOffset(year: 2026, month: 12, day: 1, hour: 11, minute: 15, second: 0, TimeSpan.Zero)));
            Assert.That(first.ContinueFrom, Is.EqualTo(new DateTimeOffset(year: 2026, month: 12, day: 1, hour: 11, minute: 20, second: 0, TimeSpan.Zero)));
            Assert.That(rest.Minutes.Select(interval => interval.Time), Is.EqualTo(new[] { first.ContinueFrom!.Value }));
            Assert.That(rest.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_instrument_with_no_minutes_in_the_window_has_an_empty_answer_by_the_interval()
    {
        LiquidationMinutesInternal hours = await ReadAsync(Eth.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(hours.Minutes, Is.Empty);
            Assert.That(hours.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found_by_the_interval()
    {
        Assert.That(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1), CandleInterval.OneHour), Throws.InstanceOf<InstrumentNotFoundException>());
    }
}