using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Contracts.Funding;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.Funding;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Funding;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.Funding;

[TestFixture]
public class GetFundingRatesQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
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

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private Task<FundingRatePointsInternal> ReadAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, CandleInterval? interval = null)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetFundingRatesQuery(instrumentId, new PointWindow(from, to, interval)), CancellationToken.None);
    }

    private Task StoreAsync(params FundingRatePoint[] points)
    {
        return _scope.ServiceProvider.GetRequiredService<IFundingRateRepository>().SaveAsync(points, CancellationToken.None);
    }

    // A point a step of the instrument from the hour on, five minutes apart, each with the number of its step.
    private Task StoreStepsAsync(int count)
    {
        return StoreAsync([.. Enumerable.Range(start: 0, count).Select(step => new FundingRatePoint(Btc.Id, Hour.AddMinutes(5 * step), step))]);
    }

    [Test]
    public async Task A_window_of_1000_points_gives_them_all_and_nothing_to_continue_from()
    {
        await StoreStepsAsync(count: 1000);

        FundingRatePointsInternal points = await ReadAsync(Btc.Id, Hour, Hour.AddDays(4));

        Assert.Multiple(() =>
        {
            Assert.That(points.Points, Has.Count.EqualTo(1000));
            Assert.That(points.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task A_window_of_more_than_1000_points_is_cut_and_tells_where_the_rest_starts()
    {
        await StoreStepsAsync(count: 1001);

        FundingRatePointsInternal first = await ReadAsync(Btc.Id, Hour, Hour.AddDays(4));
        FundingRatePointsInternal rest = await ReadAsync(Btc.Id, first.ContinueFrom!.Value, Hour.AddDays(4));

        Assert.Multiple(() =>
        {
            Assert.That(first.Points, Has.Count.EqualTo(1000));
            Assert.That(first.Points[0], Is.EqualTo(new FundingRatePointInternal(Hour, FundingRate: 0m)));
            Assert.That(first.Points[^1], Is.EqualTo(new FundingRatePointInternal(Hour.AddMinutes(5 * 999), FundingRate: 999m)));
            Assert.That(first.ContinueFrom, Is.EqualTo(Hour.AddMinutes(5 * 1000)));
            Assert.That(rest.Points, Is.EqualTo(new[] { new FundingRatePointInternal(Hour.AddMinutes(5 * 1000), FundingRate: 1000m) }));
            Assert.That(rest.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.That(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1)), Throws.InstanceOf<InstrumentNotFoundException>());
    }

    [Test]
    public async Task An_instrument_with_no_points_in_the_window_has_an_empty_answer()
    {
        await StoreAsync(new FundingRatePoint(Btc.Id, Hour.AddHours(2), rate: 5m));

        FundingRatePointsInternal points = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(points.Points, Is.Empty);
            Assert.That(points.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task The_points_of_the_window_come_oldest_first_as_they_are_stored()
    {
        // A point before the window, one at its end and one of another instrument are not of it; the steps between them were not
        // collected, and nothing stands in for them.
        await StoreAsync(
            new FundingRatePoint(Btc.Id, Hour.AddMinutes(25), rate: 0.00000331m),
            new FundingRatePoint(Btc.Id, Hour.AddMinutes(-5), rate: 1m),
            new FundingRatePoint(Btc.Id, Hour, rate: 2m),
            new FundingRatePoint(Btc.Id, Hour.AddMinutes(5), rate: 3m),
            new FundingRatePoint(Btc.Id, Hour.AddMinutes(50), rate: 4m),
            new FundingRatePoint(Eth.Id, Hour.AddMinutes(5), rate: 5m));

        FundingRatePointsInternal points = await ReadAsync(Btc.Id, Hour, Hour.AddMinutes(50));

        Assert.Multiple(() =>
        {
            Assert.That(
                points.Points,
                Is.EqualTo(
                    new[]
                    {
                        new FundingRatePointInternal(Hour, FundingRate: 2m),
                        new FundingRatePointInternal(Hour.AddMinutes(5), FundingRate: 3m),
                        new FundingRatePointInternal(Hour.AddMinutes(25), FundingRate: 0.00000331m)
                    }));
            Assert.That(points.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_interval_gives_the_rate_of_its_last_point_at_its_start()
    {
        // The scenario «Последняя точка каждого часа»: 12:55 is before the window; a point of another instrument is not of it.
        DateTimeOffset at13 = Hour.AddHours(3);
        await StoreAsync(
            new FundingRatePoint(Btc.Id, at13.AddMinutes(-5), rate: 0.00003m),
            new FundingRatePoint(Btc.Id, at13, rate: 0.00004m),
            new FundingRatePoint(Btc.Id, at13.AddMinutes(55), rate: 0.00005m),
            new FundingRatePoint(Btc.Id, at13.AddHours(1), rate: 0.00006m),
            new FundingRatePoint(Btc.Id, at13.AddHours(1).AddMinutes(55), rate: 0.000081m),
            new FundingRatePoint(Btc.Id, at13.AddHours(2).AddMinutes(50), rate: 0.0001m),
            new FundingRatePoint(Eth.Id, at13.AddMinutes(58), rate: 1m));

        FundingRatePointsInternal hours = await ReadAsync(Btc.Id, at13, at13.AddHours(3), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(
                hours.Points,
                Is.EqualTo(
                    new[]
                    {
                        new FundingRatePointInternal(at13, FundingRate: 0.00005m),
                        new FundingRatePointInternal(at13.AddHours(1), FundingRate: 0.000081m),
                        new FundingRatePointInternal(at13.AddHours(2), FundingRate: 0.0001m)
                    }));
            Assert.That(hours.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_hour_the_collection_missed_stays_a_hole()
    {
        DateTimeOffset at13 = Hour.AddHours(3);
        await StoreAsync(new FundingRatePoint(Btc.Id, at13.AddMinutes(5), rate: 1m), new FundingRatePoint(Btc.Id, at13.AddHours(2).AddMinutes(5), rate: 3m));

        FundingRatePointsInternal hours = await ReadAsync(Btc.Id, at13, at13.AddHours(3), CandleInterval.OneHour);

        Assert.That(hours.Points.Select(hour => hour.Time), Is.EqualTo(new[] { at13, at13.AddHours(2) }));
    }

    [Test]
    public async Task A_day_by_the_hour_gives_the_rate_of_the_last_step_of_each_hour_it_has()
    {
        // A point every five minutes but the hour 10:00, the rate of a step being its minute of the day.
        var day = new DateTimeOffset(year: 2026, month: 12, day: 8, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        await StoreAsync(
        [
            .. Enumerable.Range(start: 0, count: 288)
                .Select(step => day.AddMinutes(5 * step))
                .Where(time => time.Hour != 10)
                .Select(time => new FundingRatePoint(Btc.Id, time, rate: (decimal)(time - day).TotalMinutes))
        ]);

        FundingRatePointsInternal hours = await ReadAsync(Btc.Id, day, day.AddDays(1), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(
                hours.Points,
                Is.EqualTo(
                    Enumerable.Range(start: 0, count: 24)
                        .Where(hour => hour != 10)
                        .Select(hour => new FundingRatePointInternal(day.AddHours(hour), FundingRate: hour * 60 + 55))));
            Assert.That(hours.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task Five_hundred_days_come_in_one_answer_each_with_its_last_point()
    {
        var first = new DateTimeOffset(year: 2025, month: 7, day: 27, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        await StoreAsync(
        [
            .. Enumerable.Range(start: 0, count: 500)
                .SelectMany(day => new[]
                {
                    new FundingRatePoint(Btc.Id, first.AddDays(day).AddHours(9), rate: -day),
                    new FundingRatePoint(Btc.Id, first.AddDays(day).AddHours(23).AddMinutes(55), rate: day)
                })
        ]);

        FundingRatePointsInternal days = await ReadAsync(Btc.Id, first, first.AddDays(500), CandleInterval.OneDay);

        Assert.Multiple(() =>
        {
            Assert.That(days.Points, Has.Count.EqualTo(500));
            Assert.That(days.Points[^1], Is.EqualTo(new FundingRatePointInternal(first.AddDays(499), FundingRate: 499m)));
            Assert.That(days.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task A_negative_last_rate_comes_as_it_is()
    {
        await StoreAsync(new FundingRatePoint(Btc.Id, Hour.AddMinutes(5), rate: 0.0001m), new FundingRatePoint(Btc.Id, Hour.AddMinutes(55), rate: -0.00012m));

        FundingRatePointsInternal hours = await ReadAsync(Btc.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour);

        Assert.That(hours.Points, Is.EqualTo(new[] { new FundingRatePointInternal(Hour, FundingRate: -0.00012m) }));
    }

    [Test]
    public async Task The_interval_that_goes_on_gives_its_last_point_so_far()
    {
        // It is 15:12; then the point 15:15 is collected.
        DateTimeOffset at15 = Hour.AddHours(5);
        await StoreAsync(
            new FundingRatePoint(Btc.Id, at15, rate: 0.0001m),
            new FundingRatePoint(Btc.Id, at15.AddMinutes(5), rate: 0.00011m),
            new FundingRatePoint(Btc.Id, at15.AddMinutes(10), rate: 0.00009m));

        FundingRatePointsInternal before = await ReadAsync(Btc.Id, at15.AddHours(-1), at15.AddHours(1), CandleInterval.OneHour);
        await StoreAsync(new FundingRatePoint(Btc.Id, at15.AddMinutes(15), rate: 0.00012m));
        FundingRatePointsInternal after = await ReadAsync(Btc.Id, at15.AddHours(-1), at15.AddHours(1), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(before.Points, Is.EqualTo(new[] { new FundingRatePointInternal(at15, FundingRate: 0.00009m) }));
            Assert.That(after.Points, Is.EqualTo(new[] { new FundingRatePointInternal(at15, FundingRate: 0.00012m) }));
        });
    }

    [Test]
    public async Task A_window_of_more_than_1000_intervals_is_cut_and_tells_the_start_of_the_first_interval_left_out()
    {
        // 1025 hours; the first 1001 have a point each, the last 24 none.
        var from = new DateTimeOffset(year: 2026, month: 10, day: 1, hour: 0, minute: 0, second: 0, TimeSpan.Zero);
        DateTimeOffset to = from.AddHours(1025);
        await StoreAsync([.. Enumerable.Range(start: 0, count: 1001).Select(hour => new FundingRatePoint(Btc.Id, from.AddHours(hour).AddMinutes(20), hour))]);

        FundingRatePointsInternal first = await ReadAsync(Btc.Id, from, to, CandleInterval.OneHour);
        FundingRatePointsInternal rest = await ReadAsync(Btc.Id, first.ContinueFrom!.Value, to, CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(first.Points, Has.Count.EqualTo(1000));
            Assert.That(first.Points[^1].Time, Is.EqualTo(new DateTimeOffset(year: 2026, month: 11, day: 11, hour: 15, minute: 0, second: 0, TimeSpan.Zero)));
            Assert.That(first.ContinueFrom, Is.EqualTo(new DateTimeOffset(year: 2026, month: 11, day: 11, hour: 16, minute: 0, second: 0, TimeSpan.Zero)));
            Assert.That(rest.Points, Is.EqualTo(new[] { new FundingRatePointInternal(first.ContinueFrom!.Value, FundingRate: 1000m) }));
            Assert.That(rest.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task An_instrument_with_no_points_in_the_window_has_an_empty_answer_by_the_interval()
    {
        FundingRatePointsInternal days = await ReadAsync(Eth.Id, Hour.AddHours(-10), Hour.AddHours(14), CandleInterval.OneDay);

        Assert.Multiple(() =>
        {
            Assert.That(days.Points, Is.Empty);
            Assert.That(days.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found_by_the_interval()
    {
        Assert.That(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1), CandleInterval.OneHour), Throws.InstanceOf<InstrumentNotFoundException>());
    }
}