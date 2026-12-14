using Dapper;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices;

/// <summary>
///     The jobs of the database that keep the minutes, hours, days, large orders, coverage and days of the archive of the trades by price
///     for 90 days.
/// </summary>
[TestFixture]
public class TradePriceRetentionTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        await using ServiceProvider services = IntegrationEnvironment.Services();
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol], CancellationToken.None);
    }

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    // The days of the rows of the table by their time, the oldest first.
    private static async Task<string[]> StoredDaysAsync(NpgsqlConnection connection, string table, string time)
    {
        return [.. await connection.QueryAsync<string>($"SELECT to_char({time}, 'YYYY-MM-DD') FROM {table} ORDER BY {time}")];
    }

    [TestCase("Pacific/Kiritimati")]
    [TestCase("Etc/GMT+12")]
    public async Task The_days_of_the_archive_are_cut_at_90_days_of_UTC_whatever_the_time_zone_of_the_session(string zone)
    {
        var cut = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-90));
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync(
            "INSERT INTO trade_price_archive_days VALUES (@Id, @Kept::date, 'Rebuilt', now()), (@Id, @Old::date, 'Rebuilt', now())",
            new { Sol.Id, Kept = cut.ToString("yyyy-MM-dd"), Old = cut.AddDays(-1).ToString("yyyy-MM-dd") });

        await connection.ExecuteAsync($"SET TIME ZONE '{zone}'");
        await connection.ExecuteAsync("CALL trim_trade_price_archive_days(0, '{}')");

        Assert.That(await StoredDaysAsync(connection, "trade_price_archive_days", "day"), Is.EqualTo(new[] { cut.ToString("yyyy-MM-dd") }));
    }

    [TestCase("trade_price_minutes", "minute")]
    [TestCase("trade_price_hours", "hour")]
    [TestCase("trade_price_days", "day")]
    [TestCase("large_trades", "time")]
    [TestCase("trade_price_coverage", "to_time")]
    [TestCase("trade_price_archive_days", "day")]
    public async Task A_row_91_days_old_is_dropped_by_the_jobs_of_the_table_and_one_80_days_old_stays(string table, string time)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DateTimeOffset old = now.AddDays(-91);
        DateTimeOffset kept = now.AddDays(-80);
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        string insert = table switch
        {
            "large_trades" => "INSERT INTO large_trades VALUES (@Id, @Time, 'Buy', 1, 1, 1, 1)",
            "trade_price_coverage" => "INSERT INTO trade_price_coverage VALUES (@Id, @Time - INTERVAL '1 minute', @Time)",
            "trade_price_archive_days" => "INSERT INTO trade_price_archive_days VALUES (@Id, @Time::date, 'Rebuilt', @Time)",
            _ => $"INSERT INTO {table} VALUES (@Id, @Time, 1, 1, 0, 1, 0)"
        };
        await connection.ExecuteAsync(insert, new { Sol.Id, Time = old.UtcDateTime });
        await connection.ExecuteAsync(insert, new { Sol.Id, Time = kept.UtcDateTime });

        IEnumerable<int> jobs = await connection.QueryAsync<int>(
            "SELECT job_id FROM timescaledb_information.jobs WHERE hypertable_name = @Table AND proc_name = 'policy_retention' OR config ->> 'table' = @Table",
            new { Table = table });

        foreach (int job in jobs)
        {
            await connection.ExecuteAsync($"CALL run_job({job})");
        }

        Assert.That(await StoredDaysAsync(connection, table, time), Is.EqualTo(new[] { kept.UtcDateTime.ToString("yyyy-MM-dd") }));
    }
}