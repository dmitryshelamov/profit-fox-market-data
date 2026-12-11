using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;
using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Application.Commands.OrderBooks;

[TestFixture]
public class BuildOrderBookMapColumnsCommandHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _maps = _scope.ServiceProvider.GetRequiredService<IOrderBookMapRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Eth], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Hour = Midnight.AddHours(10);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookMapRepository _maps = null!;

    private Task BuildAsync(MapInterval interval, DateTimeOffset time)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>().Send(new BuildOrderBookMapColumnsCommand(interval, time), CancellationToken.None);
    }

    private async Task<IReadOnlyList<OrderBookMapColumnInternal>> ReadAsync(Instrument instrument, DateTimeOffset from, DateTimeOffset to, CandleInterval interval)
    {
        OrderBookMapInternal read = await _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetOrderBookMapQuery(instrument.Id, new OrderBookMapWindow(from, to, interval)), CancellationToken.None);

        return read.Columns;
    }

    [Test]
    public async Task A_column_of_a_day_is_built_from_the_columns_of_five_minutes_of_the_day_with_its_start_at_midnight()
    {
        await _maps.SaveAsync(
            [
                OrderBookMapColumnGenerator.Generate(Sol.Id, Midnight, samples: 300, asks: [1000]),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Midnight.AddHours(23).AddMinutes(55), samples: 100, asks: [5000])
            ],
            CancellationToken.None);

        await BuildAsync(MapInterval.OneDay, Midnight);

        OrderBookMapColumnInternal day = (await ReadAsync(Sol, Midnight, Midnight.AddDays(1), CandleInterval.OneDay)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(day.Time, Is.EqualTo(Midnight));
            Assert.That(day.Samples, Is.EqualTo(400));
            Assert.That(day.Asks, Is.EqualTo(new long[] { 2000 }));
        });
    }

    [Test]
    public async Task A_period_without_columns_of_five_minutes_gets_no_column()
    {
        await _maps.SaveAsync([OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddHours(1))], CancellationToken.None);

        await BuildAsync(MapInterval.OneHour, Hour);

        Assert.That(await ReadAsync(Sol, Hour, Hour.AddHours(2), CandleInterval.OneHour), Is.Empty);
    }

    [Test]
    public async Task Columns_of_an_hour_are_built_for_every_instrument_from_its_columns_of_five_minutes_weighted_by_their_samples()
    {
        await _maps.SaveAsync(
            [
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, samples: 300, askFrom: 5476, asks: [600_000]),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddMinutes(5), samples: 300, askFrom: 5478, asks: [100]),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddMinutes(60), samples: 300, askFrom: 5476, asks: [1]),
                OrderBookMapColumnGenerator.Generate(Eth.Id, Hour.AddMinutes(55), samples: 200)
            ],
            CancellationToken.None);

        await BuildAsync(MapInterval.OneHour, Hour);

        OrderBookMapColumnInternal sol = (await ReadAsync(Sol, Hour, Hour.AddHours(1), CandleInterval.OneHour)).Single();
        OrderBookMapColumnInternal eth = (await ReadAsync(Eth, Hour, Hour.AddHours(1), CandleInterval.OneHour)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(sol.Samples, Is.EqualTo(600));
            Assert.That(sol.AskFrom, Is.EqualTo(5476));
            Assert.That(sol.Asks, Is.EqualTo(new long[] { 300_000, 0, 50 }));
            Assert.That(eth.Samples, Is.EqualTo(200));
        });
    }
}