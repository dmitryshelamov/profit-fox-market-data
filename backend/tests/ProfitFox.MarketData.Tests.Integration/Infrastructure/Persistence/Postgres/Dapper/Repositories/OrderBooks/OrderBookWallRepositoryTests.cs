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
public class OrderBookWallRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<IOrderBookWallRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Eth], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 14, minute: 26, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Saved = Start.AddMinutes(5).AddSeconds(4);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookWallRepository _repository = null!;

    private static async Task<IReadOnlyList<Row>> StoredAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return
        [
            .. await connection.QueryAsync<Row>(
                """
                SELECT instrument_id AS "InstrumentId", side AS "Side", price AS "Price", started_at AS "StartedAt", ended_at AS "EndedAt",
                       "end" AS "End", placed AS "Placed", remaining AS "Remaining", filled AS "Filled", cancelled AS "Cancelled",
                       fills AS "Fills", saved_at AS "SavedAt"
                FROM order_book_walls
                ORDER BY started_at, side, price
                """)
        ];
    }

    private static async Task RunRetentionAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        int job = await connection.ExecuteScalarAsync<int>(
            "SELECT job_id FROM timescaledb_information.jobs WHERE proc_name = 'policy_retention' AND hypertable_name = 'order_book_walls'");
        await connection.ExecuteAsync($"CALL run_job({job})");
    }

    [Test]
    public async Task A_wall_stored_again_is_replaced()
    {
        await _repository.SaveAsync([WallGenerator.Generate(Sol.Id, Start, remaining: 3033m, fills: 2)], Saved, CancellationToken.None);

        await _repository.SaveAsync(
            [WallGenerator.Generate(Sol.Id, Start, remaining: 2000m, traded: 500m, fills: 4)],
            Saved.AddSeconds(5),
            CancellationToken.None);

        Row row = (await StoredAsync()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(row.Remaining, Is.EqualTo(2000m));
            Assert.That(row.Filled, Is.EqualTo(500m));
            Assert.That(row.Cancelled, Is.EqualTo(833m));
            Assert.That(row.Fills, Is.EqualTo(4));
            Assert.That(row.SavedAt, Is.EqualTo(Saved.AddSeconds(5)));
        });
    }

    [Test]
    public async Task A_wall_that_started_more_than_ninety_days_ago_is_dropped_by_the_retention_of_the_table()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await _repository.SaveAsync(
            [
                WallGenerator.Generate(Sol.Id, now.AddDays(-120), endedAt: now.AddDays(-120).AddHours(1), end: WallEnd.Filled),
                WallGenerator.Generate(Sol.Id, now.AddDays(-80))
            ],
            now,
            CancellationToken.None);

        await RunRetentionAsync();

        Assert.That((await StoredAsync()).Select(row => row.StartedAt.Date), Is.EqualTo(new[] { now.AddDays(-80).UtcDateTime.Date }));
    }

    [Test]
    public async Task An_open_wall_whose_row_of_the_history_was_dropped_is_still_read_back_as_open()
    {
        Wall open = WallGenerator.Generate(Sol.Id, Start);
        await _repository.SaveAsync([open], Saved, CancellationToken.None);
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        await connection.ExecuteAsync("DELETE FROM order_book_walls");

        IReadOnlyList<StoredWall> stored = await _repository.GetOpenAsync(CancellationToken.None);

        Assert.That(stored, Is.EqualTo(new[] { new StoredWall(open, Saved) }));
    }

    [Test]
    public async Task A_wall_saved_as_ended_is_no_longer_read_back_as_open()
    {
        await _repository.SaveAsync([WallGenerator.Generate(Sol.Id, Start)], Saved, CancellationToken.None);

        await _repository.SaveAsync(
            [WallGenerator.Generate(Sol.Id, Start, endedAt: Start.AddMinutes(9), end: WallEnd.Cancelled)],
            Saved.AddMinutes(5),
            CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await _repository.GetOpenAsync(CancellationToken.None), Is.Empty);
            Assert.That((await StoredAsync()).Single().End, Is.EqualTo("Cancelled"));
        });
    }

    [Test]
    public async Task The_open_walls_of_every_instrument_are_read_back_as_stored_with_when_they_were_saved_last()
    {
        Wall open = WallGenerator.Generate(Sol.Id, Start);
        Wall ofEth = WallGenerator.Generate(Eth.Id, Start.AddDays(-1), OrderBookSide.Bid, price: 1800.5m, placed: 10m, remaining: 10m, traded: 0m, fills: 0);
        await _repository.SaveAsync(
            [open, ofEth, WallGenerator.Generate(Sol.Id, Start, price: 241.00m, endedAt: Start.AddMinutes(9), end: WallEnd.Cancelled)],
            Saved,
            CancellationToken.None);

        IReadOnlyList<StoredWall> stored = await _repository.GetOpenAsync(CancellationToken.None);

        Assert.That(stored, Is.EquivalentTo(new[] { new StoredWall(open, Saved), new StoredWall(ofEth, Saved) }));
    }

    [Test]
    public async Task Walls_are_stored_with_what_they_are_now_and_when_they_were_saved()
    {
        await _repository.SaveAsync(
            [
                WallGenerator.Generate(Sol.Id, Start),
                WallGenerator.Generate(
                    Sol.Id,
                    Start.AddSeconds(1),
                    OrderBookSide.Bid,
                    price: 236.00m,
                    placed: 3333m,
                    remaining: 0m,
                    traded: 3300m,
                    fills: 40,
                    endedAt: Start.AddMinutes(7),
                    end: WallEnd.Filled)
            ],
            Saved,
            CancellationToken.None);

        IReadOnlyList<Row> rows = await StoredAsync();
        Assert.Multiple(() =>
        {
            Assert.That(
                rows[0],
                Is.EqualTo(
                    new Row
                    {
                        InstrumentId = Sol.Id,
                        Side = "Ask",
                        Price = 240.00m,
                        StartedAt = Start,
                        Placed = 3333m,
                        Remaining = 3033m,
                        Filled = 300m,
                        Cancelled = 0m,
                        Fills = 2,
                        SavedAt = Saved
                    }));
            Assert.That(rows[1].Side, Is.EqualTo("Bid"));
            Assert.That(rows[1].EndedAt, Is.EqualTo(Start.AddMinutes(7)));
            Assert.That(rows[1].End, Is.EqualTo("Filled"));
            Assert.That(rows[1].Filled, Is.EqualTo(3300m));
            Assert.That(rows[1].Cancelled, Is.EqualTo(33m));
        });
    }

    /// <summary>
    ///     A row of <c>order_book_walls</c> as its columns hold it.
    /// </summary>
    private sealed record Row
    {
        public Guid InstrumentId { get; init; }

        public string Side { get; init; } = "";

        public decimal Price { get; init; }

        public DateTimeOffset StartedAt { get; init; }

        public DateTimeOffset? EndedAt { get; init; }

        public string? End { get; init; }

        public decimal Placed { get; init; }

        public decimal Remaining { get; init; }

        public decimal Filled { get; init; }

        public decimal Cancelled { get; init; }

        public int Fills { get; init; }

        public DateTimeOffset SavedAt { get; init; }
    }
}