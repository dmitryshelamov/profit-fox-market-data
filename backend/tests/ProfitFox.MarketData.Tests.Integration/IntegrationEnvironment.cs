using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.Persistence.Postgres.FluentMigrator.Extensions;

using Testcontainers.PostgreSql;

namespace ProfitFox.MarketData.Tests.Integration;

/// <summary>
///     Starts one TimescaleDB container for the whole test assembly and migrates its database; <see cref="ResetDatabase" /> empties the
///     tables before a test.
/// </summary>
[SetUpFixture]
public class IntegrationEnvironment
{
    // Keep in sync with docker-compose.yml.
    private const string TimescaleImage = "timescale/timescaledb:2.30.2-pg17";

    private static PostgreSqlContainer Container = null!;

    /// <summary>
    ///     The connection string, with its password, of the migrated test database.
    /// </summary>
    public static string ConnectionString => Container.GetConnectionString();

    [OneTimeSetUp]
    public async Task StartContainer()
    {
        // A test database needs no durability: without syncing to disk the tests run faster.
        Container = new PostgreSqlBuilder(TimescaleImage)
            .WithCommand("-c", "fsync=off", "-c", "full_page_writes=off")
            .Build();
        await Container.StartAsync();

        await using ServiceProvider services = Services();
        services.MigrateToLatestVersion();
    }

    [OneTimeTearDown]
    public async Task StopContainer()
    {
        await Container.DisposeAsync();
    }

    /// <summary>
    ///     The services of the infrastructure over the test database; <paramref name="replace" /> registers over them what a test
    ///     watches instead.
    /// </summary>
    public static ServiceProvider Services(Action<IServiceCollection>? replace = null)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MarketData"] = ConnectionString })
            .Build();

        IServiceCollection services = new ServiceCollection().AddLogging().AddInfrastructure(configuration);
        replace?.Invoke(services);

        return services.BuildServiceProvider();
    }

    /// <summary>
    ///     Holds every statement on the candles until the connection it gives is disposed, as a slow disk would: a lock of the table in an
    ///     open transaction, which the close of the connection rolls back.
    /// </summary>
    public static async Task<NpgsqlConnection> LockCandlesAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        // The transaction stays open: disposing it here would roll it back, so the close of the connection ends it.
        NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("LOCK TABLE candles IN ACCESS EXCLUSIVE MODE", connection, transaction);
        await command.ExecuteNonQueryAsync();

        return connection;
    }

    /// <summary>
    ///     Empties every table the migrations made.
    /// </summary>
    public static async Task ResetDatabase()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "TRUNCATE instruments, bybit_listings, tinvest_shares, candles, candle_series, open_interest, funding_rates, funding_payments, " +
            "funding_payment_series, open_interest_series, liquidations, long_short_ratio, long_short_ratio_series, tinvest_trading_days, " +
            "order_book_minutes, order_book_walls, order_book_open_walls, order_book_map_5m, order_book_map_mid, order_book_map_1d, trade_price_minutes, " +
            "trade_price_hours, trade_price_days, large_trades, trade_price_coverage, trade_price_archive_days",
            connection);
        await command.ExecuteNonQueryAsync();
    }
}