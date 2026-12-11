using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

[TestFixture]
public class GetOrderBookMinutesQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _minutes = _scope.ServiceProvider.GetRequiredService<IOrderBookMinuteRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Btc, Eth, BtcSpot], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private static readonly Instrument BtcSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookMinuteRepository _minutes = null!;

    private Task<OrderBookMinutesInternal> ReadAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, CandleInterval? interval = null)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetOrderBookMinutesQuery(instrumentId, new PointWindow(from, to, interval)), CancellationToken.None);
    }

    private Task SaveAsync(params OrderBookMinute[] minutes)
    {
        return _minutes.SaveAsync(minutes, CancellationToken.None);
    }

    [Test]
    public async Task A_band_in_no_sample_of_a_minute_is_read_as_null_next_to_the_reach_of_its_side()
    {
        await SaveAsync(
            OrderBookMinuteGenerator.Generate(
                Btc.Id,
                Hour,
                bidReach: 0.0021,
                bidDepths: [100, 200, 300, null, null],
                askDepths: [110, 210, 310, null, null]));

        OrderBookMinuteInternal minute = (await ReadAsync(Btc.Id, Hour, Hour.AddHours(1))).Minutes.Single();

        Assert.Multiple(() =>
        {
            Assert.That(minute.BidReach, Is.EqualTo(0.0021).Within(1e-12));
            Assert.That(minute.AskReach, Is.Null);
            Assert.That(minute.Bands.Select(band => band.Percent), Is.EqualTo(new[] { 0.25m, 0.5m, 1m, 2m, 5m }));
            Assert.That(minute.Bands.Select(band => band.Bid), Is.EqualTo(new double?[] { 100, 200, 300, null, null }));
            Assert.That(minute.Bands.Select(band => band.Ask), Is.EqualTo(new double?[] { 110, 210, 310, null, null }));
        });
    }

    [Test]
    public async Task A_pair_whose_book_is_not_collected_has_no_minutes()
    {
        OrderBookMinutesInternal read = await ReadAsync(BtcSpot.Id, Hour, Hour.AddHours(1));

        Assert.Multiple(() =>
        {
            Assert.That(read.Minutes, Is.Empty);
            Assert.That(read.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task A_window_of_1001_minutes_gives_the_first_1000_and_where_to_continue_from()
    {
        await SaveAsync([.. Enumerable.Range(start: 0, count: 1001).Select(minute => OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(minute)))]);

        OrderBookMinutesInternal read = await ReadAsync(Btc.Id, Hour, Hour.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(read.Minutes, Has.Count.EqualTo(1000));
            Assert.That(read.Minutes[^1].Time, Is.EqualTo(Hour.AddMinutes(999)));
            Assert.That(read.ContinueFrom, Is.EqualTo(Hour.AddMinutes(1000)));
        });
    }

    [Test]
    public async Task An_hour_is_the_mean_of_its_minutes_weighted_by_their_samples_and_an_hour_without_minutes_has_no_row()
    {
        await SaveAsync(
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour, samples: 60, spread: 0.001),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(30), samples: 30, spread: 0.004),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(31), samples: 10, spread: null),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddHours(2), samples: 60, spread: 0.001),
            OrderBookMinuteGenerator.Generate(Eth.Id, Hour.AddMinutes(1), samples: 60, spread: 0.1));

        OrderBookMinutesInternal read = await ReadAsync(Btc.Id, Hour, Hour.AddHours(3), CandleInterval.OneHour);

        Assert.Multiple(() =>
        {
            Assert.That(read.Minutes.Select(hour => hour.Time), Is.EqualTo(new[] { Hour, Hour.AddHours(2) }));
            Assert.That(read.Minutes[0].Samples, Is.EqualTo(100));
            Assert.That(read.Minutes[0].Spread, Is.EqualTo(0.002).Within(1e-12));
            Assert.That(read.Minutes[0].BuySlippage, Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(read.Minutes[0].BidReach, Is.Null);
            Assert.That(read.Minutes[0].Bands.Select(band => band.Bid ?? 0), Is.All.EqualTo(1000d).Within(1e-6));
            Assert.That(read.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.ThrowsAsync<InstrumentNotFoundException>(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1)));
    }

    [Test]
    public async Task The_minutes_of_the_window_are_read_oldest_first_with_their_samples_and_means()
    {
        await SaveAsync(
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(-1)),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(25), samples: 40, spread: 0.003),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour),
            OrderBookMinuteGenerator.Generate(Btc.Id, Hour.AddMinutes(50)),
            OrderBookMinuteGenerator.Generate(Eth.Id, Hour.AddMinutes(1)));

        OrderBookMinutesInternal read = await ReadAsync(Btc.Id, Hour, Hour.AddMinutes(50));

        Assert.Multiple(() =>
        {
            Assert.That(read.Minutes.Select(minute => minute.Time), Is.EqualTo(new[] { Hour, Hour.AddMinutes(25) }));
            Assert.That(read.Minutes[1].Samples, Is.EqualTo(40));
            Assert.That(read.Minutes[1].Spread, Is.EqualTo(0.003).Within(1e-12));
            Assert.That(read.Minutes[1].SellSlippage, Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(read.ContinueFrom, Is.Null);
        });
    }
}