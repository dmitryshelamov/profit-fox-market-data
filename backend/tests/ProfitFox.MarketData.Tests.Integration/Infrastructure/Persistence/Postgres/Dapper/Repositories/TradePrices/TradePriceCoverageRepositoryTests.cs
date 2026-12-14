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
public class TradePriceCoverageRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _repository = _scope.ServiceProvider.GetRequiredService<ITradePriceCoverageRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Btc], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private ITradePriceCoverageRepository _repository = null!;

    // The stored ranges as "instrument from to".
    private static async Task<string[]> StoredAsync()
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        IEnumerable<(Guid InstrumentId, DateTime From, DateTime To)> rows = await connection.QueryAsync<(Guid, DateTime, DateTime)>(
            "SELECT instrument_id, from_time, to_time FROM trade_price_coverage ORDER BY instrument_id = @Sol DESC, from_time",
            new { Sol = Sol.Id });

        return [.. rows.Select(row => $"{(row.InstrumentId == Sol.Id ? "SOL" : "BTC")} {row.From:HH:mm} {row.To:HH:mm}")];
    }

    private Task AddAsync(params CoveredMinutes[] covered)
    {
        return _repository.AddAsync(covered, CancellationToken.None);
    }

    [Test]
    public async Task A_range_that_bridges_two_stored_ones_makes_one_range_of_the_three()
    {
        await AddAsync(new CoveredMinutes(Sol.Id, Hour, Hour.AddMinutes(5)), new CoveredMinutes(Sol.Id, Hour.AddMinutes(8), Hour.AddMinutes(10)));

        await AddAsync(new CoveredMinutes(Sol.Id, Hour.AddMinutes(4), Hour.AddMinutes(8)));

        Assert.That(await StoredAsync(), Is.EqualTo(new[] { "SOL 14:00 14:10" }));
    }

    [Test]
    public async Task A_range_that_follows_a_stored_one_extends_it_and_one_apart_is_stored_apart()
    {
        await AddAsync(new CoveredMinutes(Sol.Id, Hour, Hour.AddMinutes(5)), new CoveredMinutes(Btc.Id, Hour, Hour.AddMinutes(5)));

        await AddAsync(new CoveredMinutes(Sol.Id, Hour.AddMinutes(5), Hour.AddMinutes(6)), new CoveredMinutes(Btc.Id, Hour.AddMinutes(7), Hour.AddMinutes(8)));

        Assert.That(await StoredAsync(), Is.EqualTo(new[] { "SOL 14:00 14:06", "BTC 14:00 14:05", "BTC 14:07 14:08" }));
    }
}