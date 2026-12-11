using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

[TestFixture]
public class OrderBookMapRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<IOrderBookMapRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Eth], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookMapRepository _repository = null!;

    private static async Task<long> CountAsync(string table)
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return await connection.ExecuteScalarAsync<long>($"SELECT count(*) FROM {table}");
    }

    [Test]
    public async Task A_column_stored_again_is_replaced()
    {
        await _repository.SaveAsync([OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, samples: 100, bids: [5])], CancellationToken.None);

        await _repository.SaveAsync([OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, samples: 300, bids: [7, 8])], CancellationToken.None);

        OrderBookMapColumn column = (await _repository.GetFiveMinutesAsync(Sol.Id, Hour, Hour.AddHours(1), CancellationToken.None)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(column.Samples, Is.EqualTo(300));
            Assert.That(column.Bids, Is.EqualTo(new double[] { 7, 8 }));
        });
    }

    [Test]
    public async Task Columns_of_each_interval_go_to_the_table_kept_as_long_as_them()
    {
        await _repository.SaveAsync(
            [
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, MapInterval.FifteenMinutes),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, MapInterval.OneHour),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddHours(-2), MapInterval.FourHours),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddHours(-10), MapInterval.OneDay)
            ],
            CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await CountAsync("order_book_map_5m"), Is.EqualTo(1));
            Assert.That(await CountAsync("order_book_map_mid"), Is.EqualTo(3));
            Assert.That(await CountAsync("order_book_map_1d"), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task The_columns_of_five_minutes_of_an_instrument_are_read_back_as_stored_oldest_first()
    {
        OrderBookMapColumn later = OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddMinutes(5), bidFrom: 5468, bids: [1, 0, 3.5], askFrom: 5481, asks: [7]);
        OrderBookMapColumn first = OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, samples: 120, bids: [], asks: [2]);
        await _repository.SaveAsync(
            [later, first, OrderBookMapColumnGenerator.Generate(Eth.Id, Hour), OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddHours(1))],
            CancellationToken.None);

        IReadOnlyList<OrderBookMapColumn> read = await _repository.GetFiveMinutesAsync(Sol.Id, Hour, Hour.AddHours(1), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(read.Select(column => column.Time), Is.EqualTo(new[] { Hour, Hour.AddMinutes(5) }));
            Assert.That(read[0].Samples, Is.EqualTo(120));
            Assert.That(read[0].Bids, Is.Empty);
            Assert.That(read[1].Interval, Is.EqualTo(MapInterval.FiveMinutes));
            Assert.That(read[1].BidFrom, Is.EqualTo(5468));
            Assert.That(read[1].Bids, Is.EqualTo(new[] { 1, 0, 3.5 }));
            Assert.That(read[1].AskFrom, Is.EqualTo(5481));
            Assert.That(read[1].Asks, Is.EqualTo(new double[] { 7 }));
        });
    }

    [Test]
    public async Task The_instruments_with_columns_of_five_minutes_in_a_range_are_the_ones_with_one_there()
    {
        await _repository.SaveAsync(
            [OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddMinutes(55)), OrderBookMapColumnGenerator.Generate(Eth.Id, Hour.AddHours(1))],
            CancellationToken.None);

        IReadOnlyList<Guid> instruments = await _repository.GetInstrumentsWithFiveMinutesAsync(Hour, Hour.AddHours(1), CancellationToken.None);

        Assert.That(instruments, Is.EqualTo(new[] { Sol.Id }));
    }
}