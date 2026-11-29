using FluentMigrator.Runner;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Infrastructure;

namespace ProfitFox.MarketData.Tests.Integration.Databases;

/// <summary>
///     A database of its own in the test container, for a test that moves the migrations down and up again: the database every other test
///     shares stays at the latest version. It is dropped on dispose.
/// </summary>
internal sealed class ScratchDatabase : IAsyncDisposable
{
    private readonly string _name;

    private readonly string _connectionString;

    private readonly ServiceProvider _services;

    private ScratchDatabase(string name, string connectionString)
    {
        _name = name;
        _connectionString = connectionString;

        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MarketData"] = connectionString })
            .Build();
        _services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(IntegrationEnvironment.ConnectionString, $"DROP DATABASE {_name} WITH (FORCE)");
    }

    /// <summary>
    ///     An empty database, no migration applied yet.
    /// </summary>
    public static async Task<ScratchDatabase> CreateAsync()
    {
        var name = $"scratch_{Guid.NewGuid():N}";
        await ExecuteAsync(IntegrationEnvironment.ConnectionString, $"CREATE DATABASE {name}");

        return new ScratchDatabase(name, new NpgsqlConnectionStringBuilder(IntegrationEnvironment.ConnectionString) { Database = name }.ConnectionString);
    }

    /// <summary>
    ///     Applies every migration the database does not have yet.
    /// </summary>
    public void MigrateUp()
    {
        using IServiceScope scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp();
    }

    /// <summary>
    ///     Applies the migrations the database does not have yet up to <paramref name="version" />.
    /// </summary>
    public void MigrateUp(long version)
    {
        using IServiceScope scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateUp(version);
    }

    /// <summary>
    ///     Undoes every migration after <paramref name="version" />, the newest first.
    /// </summary>
    public void MigrateDown(long version)
    {
        using IServiceScope scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IMigrationRunner>().MigrateDown(version);
    }

    public async Task<bool> HasColumnAsync(string table, string column)
    {
        return await CountAsync($"SELECT count(*) FROM information_schema.columns WHERE table_name = '{table}' AND column_name = '{column}'") > 0;
    }

    public async Task<bool> HasTableAsync(string table)
    {
        return await CountAsync($"SELECT count(*) FROM information_schema.tables WHERE table_name = '{table}'") > 0;
    }

    /// <summary>
    ///     Runs a statement on the database, as rows a version of the code before stored.
    /// </summary>
    public async Task ExecuteAsync(string sql)
    {
        await ExecuteAsync(_connectionString, sql);
    }

    /// <summary>
    ///     The text of the first column of each row the query gives, in its order.
    /// </summary>
    public async Task<string[]> ReadAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetValue(0).ToString()!);
        }

        return [.. rows];
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}