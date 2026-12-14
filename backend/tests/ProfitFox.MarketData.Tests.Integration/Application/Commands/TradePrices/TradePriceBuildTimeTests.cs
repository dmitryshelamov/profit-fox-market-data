using System.Diagnostics;

using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Application.Commands.TradePrices;

/// <summary>
///     How long the builds of an hour and of a day of the whole market take: 1 400 instruments, an hour of minutes of 3 prices each
///     (252 000 rows, about the 230 000 an hour of the 5.5 million a day of the design), and 24 hours of 30 prices each (1 million rows of
///     hours), first in chunks not compressed, then in compressed ones, where an hour of every instrument cannot be replaced at all: its
///     rows are a part of the segment of each instrument, and unpacking them passes the limit of TimescaleDB for one transaction. The
///     times go to the design, decision 4. It stores more than a million rows, so it runs only when asked for.
/// </summary>
[TestFixture]
[Explicit("Stores more than a million rows to time the builds; run it by hand.")]
public class TradePriceBuildTimeTests
{
    [OneTimeSetUp]
    public async Task StoreAsync()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        Instrument[] instruments =
            [.. Enumerable.Range(start: 0, count: 1400).Select(number => InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear($"C{number}")))];
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync(instruments, CancellationToken.None);
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        await connection.ExecuteAsync(
            """
            INSERT INTO trade_price_minutes
            SELECT id, @Hour + minute * INTERVAL '1 minute', 100 + price * 0.01, 0.01, 0.02, 1, 1
            FROM instruments, generate_series(0, 59) AS minute, generate_series(0, 2) AS price;

            INSERT INTO trade_price_hours
            SELECT id, @Day + hour * INTERVAL '1 hour', 100 + price * 0.01, 0.6, 1.2, 60, 60
            FROM instruments, generate_series(0, 23) AS hour, generate_series(0, 29) AS price
            WHERE @Day + hour * INTERVAL '1 hour' <> @Hour;
            """,
            new { Hour = Hour.UtcDateTime, Day = Day.UtcDateTime },
            commandTimeout: 600);
    }

    [OneTimeTearDown]
    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
    }

    // Five days back: a chunk of then can be compressed, as the ones of the history are.
    private static readonly DateTimeOffset Day = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-5);

    private static readonly DateTimeOffset Hour = Day.AddHours(14);

    private ServiceProvider _services = null!;

    private async Task<TimeSpan> BuildAsync(TradePricePeriod period, DateTimeOffset time)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        var watch = Stopwatch.StartNew();
        await scope.ServiceProvider.GetRequiredService<ITradePricePeriodRepository>().BuildAsync(period, time, CancellationToken.None);

        return watch.Elapsed;
    }

    [Test]
    public async Task The_builds_of_an_hour_and_a_day_of_the_whole_market_take_this_long()
    {
        await BuildAsync(TradePricePeriod.Hour, Hour);
        TimeSpan hour = await BuildAsync(TradePricePeriod.Hour, Hour);
        TimeSpan day = await BuildAsync(TradePricePeriod.Day, Day);
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        foreach (string table in new[] { "trade_price_minutes", "trade_price_hours", "trade_price_days" })
        {
            await connection.ExecuteAsync($"SELECT compress_chunk(chunk) FROM show_chunks('{table}') AS chunk", commandTimeout: 600);
        }

        TimeSpan compressedDay = await BuildAsync(TradePricePeriod.Day, Day);

        // An hour of every instrument is a part of the segment of each in a compressed chunk: its rows must be unpacked to be replaced.
        string compressedHour;

        try
        {
            compressedHour = $"{(await BuildAsync(TradePricePeriod.Hour, Hour)).TotalMilliseconds:0} ms";
        }
        catch (Exception exception) when (exception.InnerException is PostgresException { SqlState: "53400" } or PostgresException { SqlState: "53400" })
        {
            compressedHour = "refused: tuple decompression limit exceeded";
        }

        await TestContext.Out.WriteLineAsync(
            $"hour {hour.TotalMilliseconds:0} ms, day {day.TotalMilliseconds:0} ms; compressed: day {compressedDay.TotalMilliseconds:0} ms, "
            + $"hour {compressedHour}");
        Assert.That(new[] { hour, day, compressedDay }, Has.All.LessThan(TimeSpan.FromMinutes(1)));
    }
}