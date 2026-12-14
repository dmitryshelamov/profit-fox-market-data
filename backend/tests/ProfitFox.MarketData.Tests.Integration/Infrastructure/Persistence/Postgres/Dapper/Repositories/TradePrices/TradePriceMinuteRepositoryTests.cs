using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

[TestFixture]
public class TradePriceMinuteRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<ITradePriceMinuteRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Btc], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Minute = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 5, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private ITradePriceMinuteRepository _repository = null!;

    private static async Task<IReadOnlyList<Row>> StoredAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return
        [
            .. await connection.QueryAsync<Row>(
                """
                SELECT instrument_id AS "InstrumentId", minute AS "Minute", price AS "Price", buy_volume AS "BuyVolume",
                       sell_volume AS "SellVolume", buy_count AS "BuyCount", sell_count AS "SellCount"
                FROM trade_price_minutes
                ORDER BY instrument_id, minute, price
                """)
        ];
    }

    [Test]
    public async Task A_row_stored_again_is_replaced()
    {
        await _repository.SaveAsync(
            [new TradePriceMinute(Sol.Id, Minute, [new TradePriceRow(price: 58.10m, buyVolume: 1m, sellVolume: 0m, buyCount: 1, sellCount: 0)])],
            CancellationToken.None);

        await _repository.SaveAsync(
            [new TradePriceMinute(Sol.Id, Minute, [new TradePriceRow(price: 58.10m, buyVolume: 2m, sellVolume: 1.5m, buyCount: 1, sellCount: 1)])],
            CancellationToken.None);

        Assert.That(
            await StoredAsync(),
            Is.EqualTo(new[] { new Row { InstrumentId = Sol.Id, Minute = Minute, Price = 58.10m, BuyVolume = 2m, SellVolume = 1.5m, BuyCount = 1, SellCount = 1 } }));
    }

    [Test]
    public async Task The_minutes_of_several_instruments_are_stored_together_a_row_a_price()
    {
        await _repository.SaveAsync(
            [
                new TradePriceMinute(
                    Sol.Id,
                    Minute,
                    [
                        new TradePriceRow(price: 58.10m, buyVolume: 2m, sellVolume: 1.5m, buyCount: 1, sellCount: 1),
                        new TradePriceRow(price: 58.11m, buyVolume: 3m, sellVolume: 0m, buyCount: 1, sellCount: 0)
                    ]),
                new TradePriceMinute(Btc.Id, Minute.AddMinutes(1), [new TradePriceRow(price: 90000.5m, buyVolume: 0m, sellVolume: 0.001m, buyCount: 0, sellCount: 1)])
            ],
            CancellationToken.None);

        IReadOnlyList<Row> stored = await StoredAsync();

        Assert.That(
            stored,
            Is.EquivalentTo(
                new[]
                {
                    new Row { InstrumentId = Sol.Id, Minute = Minute, Price = 58.10m, BuyVolume = 2m, SellVolume = 1.5m, BuyCount = 1, SellCount = 1 },
                    new Row { InstrumentId = Sol.Id, Minute = Minute, Price = 58.11m, BuyVolume = 3m, SellVolume = 0m, BuyCount = 1, SellCount = 0 },
                    new Row { InstrumentId = Btc.Id, Minute = Minute.AddMinutes(1), Price = 90000.5m, BuyVolume = 0m, SellVolume = 0.001m, BuyCount = 0, SellCount = 1 }
                }));
    }

    /// <summary>
    ///     A row of <c>trade_price_minutes</c> as its columns hold it.
    /// </summary>
    private sealed record Row
    {
        public Guid InstrumentId { get; init; }

        public DateTimeOffset Minute { get; init; }

        public decimal Price { get; init; }

        public decimal BuyVolume { get; init; }

        public decimal SellVolume { get; init; }

        public int BuyCount { get; init; }

        public int SellCount { get; init; }
    }
}