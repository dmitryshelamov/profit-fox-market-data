using System.Diagnostics;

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

/// <summary>
///     The loading of history writes the days of the archive into chunks compressed already: a day of the size of BTCUSDT, about 500 000
///     rows of minutes, has to be written in under a minute, or the loading of 90 days of the whole market would not keep up.
/// </summary>
[TestFixture]
public class TradePriceArchiveCompressedDayTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Btc], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    // 1 440 minutes of 348 prices each: 501 120 rows.
    private const int PricesAMinute = 348;

    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(1);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private static TradePriceMinute[] Minutes(DateTimeOffset day, decimal volume)
    {
        return
        [
            .. Enumerable.Range(start: 0, count: 1440)
                .Select(minute => new TradePriceMinute(
                    Btc.Id,
                    day.AddMinutes(minute),
                    [
                        .. Enumerable.Range(start: 0, PricesAMinute)
                            .Select(price => new TradePriceRow(90_000m + minute + price * 0.1m, volume, sellVolume: 0.002m, buyCount: 3, sellCount: 1))
                    ]))
        ];
    }

    [Test]
    public async Task A_day_of_half_a_million_rows_replaces_its_day_in_compressed_chunks_within_a_minute()
    {
        DateOnly day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-5);
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        ITradePriceArchiveRepository archive = _scope.ServiceProvider.GetRequiredService<ITradePriceArchiveRepository>();
        LargeTrade[] trades =
        [
            .. Enumerable.Range(start: 0, count: 1000)
                .Select(trade => new LargeTrade(Btc.Id, start.AddSeconds(trade * 80), TradeSide.Buy, price: 90_000m, volume: 1m, turnover: 90_000m, fills: 4))
        ];

        // The stream saved the day, and the chunks of the day were compressed since.
        await archive.ReplaceDayAsync(Btc.Id, day, Minutes(start, volume: 0.001m), trades, DateTimeOffset.UtcNow, CancellationToken.None);
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        foreach (string table in new[] { "trade_price_minutes", "trade_price_hours", "trade_price_days", "large_trades" })
        {
            await connection.ExecuteAsync($"SELECT compress_chunk(chunk) FROM show_chunks('{table}') AS chunk", commandTimeout: 600);
        }

        TradePriceMinute[] rebuilt = Minutes(start, volume: 0.005m);
        var watch = Stopwatch.StartNew();
        await archive.ReplaceDayAsync(Btc.Id, day, rebuilt, trades, DateTimeOffset.UtcNow, CancellationToken.None);
        watch.Stop();
        await TestContext.Out.WriteLineAsync($"A day of {rebuilt.Sum(minute => minute.Rows.Count)} rows replaced in compressed chunks in {watch.Elapsed}.");

        long rows = await connection.ExecuteScalarAsync<long>("SELECT count(*) FROM trade_price_minutes WHERE buy_volume = 0.005");
        Assert.Multiple(() =>
        {
            Assert.That(rows, Is.EqualTo(1440 * PricesAMinute));
            Assert.That(watch.Elapsed, Is.LessThan(Budget));
        });
    }
}