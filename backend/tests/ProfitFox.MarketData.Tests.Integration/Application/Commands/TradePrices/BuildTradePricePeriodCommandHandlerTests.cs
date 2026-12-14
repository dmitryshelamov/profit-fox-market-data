using System.Globalization;

using Dapper;

using MediatR;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Application.Commands.TradePrices;

[TestFixture]
public class BuildTradePricePeriodCommandHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        _minutes = _scope.ServiceProvider.GetRequiredService<ITradePriceMinuteRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Btc], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Hour = Midnight.AddHours(14);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private ITradePriceMinuteRepository _minutes = null!;

    private Task BuildAsync(TradePricePeriod period, DateTimeOffset time)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>().Send(new BuildTradePricePeriodCommand(period, time), CancellationToken.None);
    }

    private async Task BuildDayAsync()
    {
        for (var hour = 0; hour < 24; hour++)
        {
            await BuildAsync(TradePricePeriod.Hour, Midnight.AddHours(hour));
        }

        await BuildAsync(TradePricePeriod.Day, Midnight);
    }

    private Task SaveAsync(Instrument instrument, DateTimeOffset minute, params TradePriceRow[] rows)
    {
        return _minutes.SaveAsync([new TradePriceMinute(instrument.Id, minute, rows)], CancellationToken.None);
    }

    private static TradePriceRow Bought(decimal price, decimal volume)
    {
        return new TradePriceRow(price, volume, sellVolume: 0m, buyCount: 1, sellCount: 0);
    }

    // The rows of a table of periods, its time column named by the table, as "instrument time price buy sell buys sells".
    private static async Task<string[]> StoredAsync(string table, string time)
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        IEnumerable<(Guid InstrumentId, DateTime Time, decimal Price, decimal BuyVolume, decimal SellVolume, int BuyCount, int SellCount)> rows =
            await connection.QueryAsync<(Guid, DateTime, decimal, decimal, decimal, int, int)>(
                $"SELECT instrument_id, {time}, price, buy_volume, sell_volume, buy_count, sell_count FROM {table} ORDER BY {time}, instrument_id, price");

        return
        [
            .. rows.Select(row => string.Create(
                CultureInfo.InvariantCulture,
                $"{(row.InstrumentId == Sol.Id ? "SOL" : "BTC")} {row.Time:yyyy-MM-dd HH:mm} {row.Price:0.####} "
                + $"{row.BuyVolume:0.####} {row.SellVolume:0.####} {row.BuyCount} {row.SellCount}"))
        ];
    }

    [Test]
    public async Task A_day_built_again_after_the_archive_changed_its_minutes_has_the_sums_of_the_new_minutes_in_its_hours_and_in_itself()
    {
        await SaveAsync(Sol, Hour.AddMinutes(5), Bought(price: 58.10m, volume: 2m), Bought(price: 58.20m, volume: 1m));
        await BuildDayAsync();

        // The archive replaced the minutes of the day: the minute of 14:05 lost its row of 58.20, and 10:00 has a row the stream missed.
        await using (var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString))
        {
            await connection.ExecuteAsync("DELETE FROM trade_price_minutes");
        }

        await SaveAsync(Sol, Hour.AddMinutes(5), Bought(price: 58.10m, volume: 2.5m));
        await SaveAsync(Sol, Midnight.AddHours(10), Bought(price: 57m, volume: 4m));
        await BuildDayAsync();

        string[] hours = await StoredAsync("trade_price_hours", "hour");
        string[] days = await StoredAsync("trade_price_days", "day");
        Assert.Multiple(() =>
        {
            Assert.That(hours, Is.EqualTo(new[] { "SOL 2026-12-13 10:00 57 4 0 1 0", "SOL 2026-12-13 14:00 58.1 2.5 0 1 0" }));
            Assert.That(days, Is.EqualTo(new[] { "SOL 2026-12-13 00:00 57 4 0 1 0", "SOL 2026-12-13 00:00 58.1 2.5 0 1 0" }));
        });
    }

    [Test]
    public async Task A_day_is_built_from_its_hours_a_row_a_price_for_every_instrument()
    {
        await SaveAsync(Sol, Midnight.AddMinutes(1), Bought(price: 58.10m, volume: 2m));
        await SaveAsync(Sol, Midnight.AddHours(23).AddMinutes(59), new TradePriceRow(price: 58.10m, buyVolume: 0m, sellVolume: 3m, buyCount: 0, sellCount: 2));
        await SaveAsync(Btc, Midnight.AddHours(12), Bought(price: 90000m, volume: 0.5m));
        await SaveAsync(Sol, Midnight.AddDays(1), Bought(price: 58.10m, volume: 100m));

        await BuildDayAsync();

        Assert.That(
            await StoredAsync("trade_price_days", "day"),
            Is.EquivalentTo(new[] { "SOL 2026-12-13 00:00 58.1 2 3 1 2", "BTC 2026-12-13 00:00 90000 0.5 0 1 0" }));
    }

    [Test]
    public async Task An_hour_is_built_from_its_minutes_a_row_a_price_with_their_sums()
    {
        await SaveAsync(Sol, Hour.AddMinutes(5), Bought(price: 58.10m, volume: 2m));
        await SaveAsync(
            Sol,
            Hour.AddMinutes(40),
            Bought(price: 58.10m, volume: 1m),
            new TradePriceRow(price: 58.11m, buyVolume: 0m, sellVolume: 1.5m, buyCount: 0, sellCount: 1));
        await SaveAsync(Sol, Hour.AddMinutes(-1), Bought(price: 58.10m, volume: 7m));
        await SaveAsync(Sol, Hour.AddHours(1), Bought(price: 58.10m, volume: 9m));

        await BuildAsync(TradePricePeriod.Hour, Hour);

        Assert.That(
            await StoredAsync("trade_price_hours", "hour"),
            Is.EqualTo(new[] { "SOL 2026-12-13 14:00 58.1 3 0 2 0", "SOL 2026-12-13 14:00 58.11 0 1.5 0 1" }));
    }
}