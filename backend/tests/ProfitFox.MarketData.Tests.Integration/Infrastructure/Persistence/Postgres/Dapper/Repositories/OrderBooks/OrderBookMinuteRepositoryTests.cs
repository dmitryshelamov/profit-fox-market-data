using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks;

[TestFixture]
public class OrderBookMinuteRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<IOrderBookMinuteRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Btc, Eth], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Minute = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 9, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Eth = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("ETH"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookMinuteRepository _repository = null!;

    // The stored rows, by instrument and time, as the columns hold them.
    private static async Task<IReadOnlyList<Row>> StoredAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return
        [
            .. await connection.QueryAsync<Row>(
                """
                SELECT instrument_id AS "InstrumentId", time AS "Time", samples AS "Samples", spread AS "Spread", buy_slippage AS "BuySlippage",
                       sell_slippage AS "SellSlippage", bid_reach AS "BidReach", ask_reach AS "AskReach", bid_025 AS "Bid025", bid_050 AS "Bid050",
                       bid_100 AS "Bid100", bid_200 AS "Bid200", bid_500 AS "Bid500", ask_025 AS "Ask025", ask_500 AS "Ask500"
                FROM order_book_minutes
                ORDER BY time, instrument_id
                """)
        ];
    }

    [Test]
    public async Task A_minute_stored_again_is_replaced()
    {
        await _repository.SaveAsync([OrderBookMinuteGenerator.Generate(Btc.Id, Minute, samples: 40, spread: 0.003)], CancellationToken.None);

        await _repository.SaveAsync([OrderBookMinuteGenerator.Generate(Btc.Id, Minute, samples: 60, spread: 0.001)], CancellationToken.None);

        IReadOnlyList<Row> rows = await StoredAsync();
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Samples, Is.EqualTo(60));
            Assert.That(rows[0].Spread, Is.EqualTo(0.001).Within(1e-12));
        });
    }

    [Test]
    public async Task Minutes_are_stored_with_their_samples_and_means_and_a_value_in_no_sample_as_null()
    {
        await _repository.SaveAsync(
            [
                OrderBookMinuteGenerator.Generate(
                    Btc.Id,
                    Minute,
                    samples: 60,
                    spread: 0.0001,
                    bidReach: 0.0021,
                    bidDepths: [null, null, null, null, null],
                    askDepths: [100, 200, 300, 400, 500]),
                OrderBookMinuteGenerator.Generate(Eth.Id, Minute, samples: 30, spread: null)
            ],
            CancellationToken.None);

        IReadOnlyList<Row> rows = await StoredAsync();
        Row btc = rows.Single(row => row.InstrumentId == Btc.Id);
        Row eth = rows.Single(row => row.InstrumentId == Eth.Id);
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(btc.Time, Is.EqualTo(Minute));
            Assert.That(btc.Samples, Is.EqualTo(60));
            Assert.That(btc.Spread, Is.EqualTo(0.0001).Within(1e-12));
            Assert.That(btc.BuySlippage, Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(btc.SellSlippage, Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(btc.BidReach, Is.EqualTo(0.0021).Within(1e-12));
            Assert.That(btc.AskReach, Is.Null);
            Assert.That(new[] { btc.Bid025, btc.Bid050, btc.Bid100, btc.Bid200, btc.Bid500 }, Is.All.Null);
            Assert.That(btc.Ask025, Is.EqualTo(100).Within(1e-9));
            Assert.That(btc.Ask500, Is.EqualTo(500).Within(1e-9));
            Assert.That(eth.Samples, Is.EqualTo(30));
            Assert.That(eth.Spread, Is.Null);
        });
    }

    /// <summary>
    ///     A row of <c>order_book_minutes</c>, a part of its depths.
    /// </summary>
    private sealed record Row
    {
        public Guid InstrumentId { get; init; }

        public DateTimeOffset Time { get; init; }

        public short Samples { get; init; }

        public double? Spread { get; init; }

        public double? BuySlippage { get; init; }

        public double? SellSlippage { get; init; }

        public double? BidReach { get; init; }

        public double? AskReach { get; init; }

        public double? Bid025 { get; init; }

        public double? Bid050 { get; init; }

        public double? Bid100 { get; init; }

        public double? Bid200 { get; init; }

        public double? Bid500 { get; init; }

        public double? Ask025 { get; init; }

        public double? Ask500 { get; init; }
    }
}