using Dapper;

using MediatR;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

[TestFixture]
public class GetOrderBookMapQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _maps = _scope.ServiceProvider.GetRequiredService<IOrderBookMapRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, SolSpot], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument SolSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookMapRepository _maps = null!;

    private Task<OrderBookMapInternal> ReadAsync(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, CandleInterval interval)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new GetOrderBookMapQuery(instrumentId, new OrderBookMapWindow(from, to, interval)), CancellationToken.None);
    }

    private static async Task RunRetentionAsync(string table)
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        int job = await connection.ExecuteScalarAsync<int>(
            "SELECT job_id FROM timescaledb_information.jobs WHERE proc_name = 'policy_retention' AND hypertable_name = @Table",
            new { Table = table });
        await connection.ExecuteAsync($"CALL run_job({job})");
    }

    [Test]
    public async Task A_column_comes_with_its_rows_in_whole_units_of_the_quote_asset()
    {
        await _maps.SaveAsync(
            [OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, bidFrom: 5470, bids: [120_000.4, 0, 80_000], askFrom: 5480, asks: [10.6])],
            CancellationToken.None);

        OrderBookMapInternal read = await ReadAsync(Sol.Id, Hour, Hour.AddHours(1), CandleInterval.FiveMinutes);

        Assert.Multiple(() =>
        {
            Assert.That(read.Step, Is.EqualTo(0.001m));
            Assert.That(read.Columns, Has.Count.EqualTo(1));
            Assert.That(read.Columns[0].Time, Is.EqualTo(Hour));
            Assert.That(read.Columns[0].Samples, Is.EqualTo(300));
            Assert.That(read.Columns[0].BidFrom, Is.EqualTo(5470));
            Assert.That(read.Columns[0].Bids, Is.EqualTo(new long[] { 120_000, 0, 80_000 }));
            Assert.That(read.Columns[0].AskFrom, Is.EqualTo(5480));
            Assert.That(read.Columns[0].Asks, Is.EqualTo(new long[] { 11 }));
            Assert.That(read.ContinueFrom, Is.Null);
        });
    }

    [Test]
    public async Task A_column_of_a_day_300_days_old_stays_after_the_retention_and_one_of_five_minutes_two_weeks_old_does_not()
    {
        DateTimeOffset day = MapInterval.OneDay.StartOf(DateTimeOffset.UtcNow.AddDays(-300));
        DateTimeOffset fiveMinutes = MapInterval.FiveMinutes.StartOf(DateTimeOffset.UtcNow.AddDays(-14));
        await _maps.SaveAsync(
            [OrderBookMapColumnGenerator.Generate(Sol.Id, day, MapInterval.OneDay), OrderBookMapColumnGenerator.Generate(Sol.Id, fiveMinutes)],
            CancellationToken.None);

        await RunRetentionAsync("order_book_map_5m");
        await RunRetentionAsync("order_book_map_1d");

        Assert.Multiple(async () =>
        {
            Assert.That((await ReadAsync(Sol.Id, fiveMinutes, fiveMinutes.AddMinutes(5), CandleInterval.FiveMinutes)).Columns, Is.Empty);
            Assert.That((await ReadAsync(Sol.Id, day, day.AddDays(1), CandleInterval.OneDay)).Columns, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task A_pair_whose_book_is_not_collected_has_no_columns()
    {
        OrderBookMapInternal read = await ReadAsync(SolSpot.Id, Hour, Hour.AddHours(1), CandleInterval.FiveMinutes);

        Assert.That(read.Columns, Is.Empty);
    }

    [Test]
    public async Task A_window_of_201_columns_gives_the_first_200_and_where_to_continue_from()
    {
        await _maps.SaveAsync(
            [.. Enumerable.Range(start: 0, count: 201).Select(column => OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddMinutes(column * 5)))],
            CancellationToken.None);

        OrderBookMapInternal read = await ReadAsync(Sol.Id, Hour, Hour.AddDays(1), CandleInterval.FiveMinutes);

        Assert.Multiple(() =>
        {
            Assert.That(read.Columns, Has.Count.EqualTo(200));
            Assert.That(read.ContinueFrom, Is.EqualTo(Hour.AddMinutes(1000)));
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.ThrowsAsync<InstrumentNotFoundException>(() => ReadAsync(Guid.NewGuid(), Hour, Hour.AddHours(1), CandleInterval.FiveMinutes));
    }

    [Test]
    public async Task The_columns_are_kept_ten_days_for_five_minutes_ninety_days_up_to_four_hours_and_730_days_for_a_day()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        var kept = (await connection.QueryAsync<(string Table, string DropAfter)>(
                """
                SELECT hypertable_name, config ->> 'drop_after'
                FROM timescaledb_information.jobs
                WHERE proc_name = 'policy_retention' AND hypertable_name LIKE 'order_book_map_%'
                """))
            .ToDictionary(job => job.Table, job => job.DropAfter);

        Assert.That(
            kept,
            Is.EquivalentTo(
                new Dictionary<string, string>
                {
                    ["order_book_map_5m"] = "10 days",
                    ["order_book_map_mid"] = "90 days",
                    ["order_book_map_1d"] = "730 days"
                }));
    }

    [Test]
    public async Task The_columns_of_each_interval_are_read_apart()
    {
        await _maps.SaveAsync(
            [
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, samples: 300),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, MapInterval.FifteenMinutes, samples: 900),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour, MapInterval.OneHour, samples: 3600),
                OrderBookMapColumnGenerator.Generate(Sol.Id, Hour.AddHours(-10), MapInterval.OneDay, samples: 86_400)
            ],
            CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That((await ReadAsync(Sol.Id, Hour, Hour.AddHours(1), CandleInterval.FiveMinutes)).Columns.Single().Samples, Is.EqualTo(300));
            Assert.That((await ReadAsync(Sol.Id, Hour, Hour.AddHours(1), CandleInterval.FifteenMinutes)).Columns.Single().Samples, Is.EqualTo(900));
            Assert.That((await ReadAsync(Sol.Id, Hour, Hour.AddHours(1), CandleInterval.OneHour)).Columns.Single().Samples, Is.EqualTo(3600));
            Assert.That((await ReadAsync(Sol.Id, Hour.AddHours(-2), Hour.AddHours(2), CandleInterval.FourHours)).Columns, Is.Empty);
            Assert.That((await ReadAsync(Sol.Id, Hour.AddHours(-10), Hour.AddHours(14), CandleInterval.OneDay)).Columns.Single().Samples, Is.EqualTo(86_400));
        });
    }
}