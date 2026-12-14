using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

[TestFixture]
public class LargeTradeRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<ILargeTradeRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Time = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 21, second: 7, TimeSpan.Zero).AddMilliseconds(312);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private ILargeTradeRepository _repository = null!;

    private static async Task<IReadOnlyList<Row>> StoredAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return
        [
            .. await connection.QueryAsync<Row>(
                """
                SELECT instrument_id AS "InstrumentId", time AS "Time", side AS "Side", price AS "Price", volume AS "Volume",
                       turnover AS "Turnover", fills AS "Fills"
                FROM large_trades
                ORDER BY time, side
                """)
        ];
    }

    [Test]
    public async Task An_order_stored_again_is_replaced()
    {
        await _repository.SaveAsync([new LargeTrade(Sol.Id, Time, TradeSide.Buy, price: 50m, volume: 200m, turnover: 10_000m, fills: 1)], CancellationToken.None);

        await _repository.SaveAsync([new LargeTrade(Sol.Id, Time, TradeSide.Buy, price: 50m, volume: 250m, turnover: 12_500m, fills: 2)], CancellationToken.None);

        Assert.That(
            await StoredAsync(),
            Is.EqualTo(new[] { new Row { InstrumentId = Sol.Id, Time = Time, Side = "Buy", Price = 50m, Volume = 250m, Turnover = 12_500m, Fills = 2 } }));
    }

    [Test]
    public async Task An_order_stored_again_smaller_than_it_is_stored_stays_as_it_is()
    {
        await _repository.SaveAsync([new LargeTrade(Sol.Id, Time, TradeSide.Buy, price: 50m, volume: 250m, turnover: 12_500m, fills: 2)], CancellationToken.None);

        // A late fill of the order, forgotten by then, comes as an order of its own.
        await _repository.SaveAsync([new LargeTrade(Sol.Id, Time, TradeSide.Buy, price: 50m, volume: 50m, turnover: 2_500m, fills: 1)], CancellationToken.None);

        Assert.That((await StoredAsync()).Single().Turnover, Is.EqualTo(12_500m));
    }

    [Test]
    public async Task Orders_of_two_sides_at_one_millisecond_are_stored_apart_to_the_millisecond()
    {
        await _repository.SaveAsync(
            [
                new LargeTrade(Sol.Id, Time, TradeSide.Buy, price: 58.11m, volume: 2812m, turnover: 163_408.48m, fills: 9),
                new LargeTrade(Sol.Id, Time, TradeSide.Sell, price: 50m, volume: 240m, turnover: 12_000m, fills: 1)
            ],
            CancellationToken.None);

        Assert.That(
            await StoredAsync(),
            Is.EqualTo(
                new[]
                {
                    new Row { InstrumentId = Sol.Id, Time = Time, Side = "Buy", Price = 58.11m, Volume = 2812m, Turnover = 163_408.48m, Fills = 9 },
                    new Row { InstrumentId = Sol.Id, Time = Time, Side = "Sell", Price = 50m, Volume = 240m, Turnover = 12_000m, Fills = 1 }
                }));
    }

    /// <summary>
    ///     A row of <c>large_trades</c> as its columns hold it.
    /// </summary>
    private sealed record Row
    {
        public Guid InstrumentId { get; init; }

        public DateTimeOffset Time { get; init; }

        public string Side { get; init; } = "";

        public decimal Price { get; init; }

        public decimal Volume { get; init; }

        public decimal Turnover { get; init; }

        public int Fills { get; init; }
    }
}