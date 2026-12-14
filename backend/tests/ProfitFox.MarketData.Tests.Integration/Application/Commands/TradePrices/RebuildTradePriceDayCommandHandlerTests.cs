using System.Globalization;

using Dapper;

using MediatR;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using NSubstitute;
using NSubstitute.Core;

using ProfitFox.MarketData.Application.Commands.TradePrices.AddTradePriceCoverage;
using ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;
using ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;
using ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Application.Commands.TradePrices;

/// <summary>
///     The rebuilding of a day from the archive of trades through the database, the archive answered by a substitute by symbol and day.
/// </summary>
[TestFixture]
public class RebuildTradePriceDayCommandHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _files = [];
        _failures = [];
        _asked = [];
        _archive = Substitute.For<IBybitTradeArchiveClient>();
        _archive.ReadTradesAsync(Arg.Any<BybitListedInstrument>(), Arg.Any<DateOnly>(), Arg.Any<Action<BybitArchiveTrade>>(), Arg.Any<CancellationToken>())
            .Returns(Read);
        _services = IntegrationEnvironment.Services(services => services.AddSingleton(_archive));
        _scope = _services.CreateAsyncScope();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Young, YoungSpot], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateOnly Yesterday = new DateOnly(year: 2026, month: 12, day: 13);

    private static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    // 03:00 of 14.12: the archive of 13.12 is due since 02:00.
    private static readonly DateTimeOffset RequestedAt = Midnight.AddDays(1).AddHours(3);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly DateTimeOffset Launched = new DateTimeOffset(year: 2026, month: 12, day: 1, hour: 8, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Young = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("NEW", launchTime: Launched));

    // A pair of spot: Bybit tells no launch of one.
    private static readonly Instrument YoungSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("FRESH"));

    private Dictionary<(string Symbol, DateOnly Day), BybitArchiveTrade[]> _files = null!;
    private Dictionary<DateOnly, Exception> _failures = null!;
    private List<DateOnly> _asked = null!;
    private IBybitTradeArchiveClient _archive = null!;
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private Task<long?> Read(CallInfo call)
    {
        DateOnly day = call.Arg<DateOnly>();
        _asked.Add(day);

        if (_failures.TryGetValue(day, out Exception? failure))
        {
            return Task.FromException<long?>(failure);
        }

        if (!_files.TryGetValue((call.Arg<BybitListedInstrument>()!.Symbol, day), out BybitArchiveTrade[]? trades))
        {
            return Task.FromResult<long?>(null);
        }

        foreach (BybitArchiveTrade trade in trades)
        {
            call.Arg<Action<BybitArchiveTrade>>()!(trade);
        }

        return Task.FromResult<long?>(trades.Length * 100L);
    }

    private Task<RebuildTradePriceDayResult> RebuildAsync(Instrument instrument, DateOnly from, DateTimeOffset requestedAt)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new RebuildTradePriceDayCommand(instrument.Id, from, requestedAt, LargeTradeMinTurnover: 10_000m), CancellationToken.None);
    }

    private static BybitArchiveTrade Bought(DateTimeOffset time, decimal price, decimal size)
    {
        return new BybitArchiveTrade(time, price, size, TakerIsBuyer: true);
    }

    private static BybitArchiveTrade Sold(DateTimeOffset time, decimal price, decimal size)
    {
        return new BybitArchiveTrade(time, price, size, TakerIsBuyer: false);
    }

    // The stream saved minutes of the day, as the collection does.
    private async Task StreamAsync(DateTimeOffset minute, decimal price, decimal buyVolume)
    {
        await _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(
                new SaveTradePriceMinutesCommand(
                    [new TradePriceMinute(Sol.Id, minute, [new TradePriceRow(price, buyVolume, sellVolume: 0m, buyCount: 1, sellCount: 0)])]),
                CancellationToken.None);
    }

    // The rows of a table as "time price buy sell buys sells", the time in the format given.
    private static async Task<string[]> RowsAsync(string table, string time, string format = "dd.MM HH:mm")
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);
        IEnumerable<(DateTime Time, decimal Price, decimal BuyVolume, decimal SellVolume, int BuyCount, int SellCount)> rows =
            await connection.QueryAsync<(DateTime, decimal, decimal, decimal, int, int)>(
                $"SELECT {time}, price, buy_volume, sell_volume, buy_count, sell_count FROM {table} WHERE instrument_id = @Id ORDER BY {time}, price",
                new { Sol.Id });

        return
        [
            .. rows.Select(row => string.Create(
                CultureInfo.InvariantCulture,
                $"{row.Time.ToString(format, CultureInfo.InvariantCulture)} {row.Price:0.####} "
                + $"{row.BuyVolume:0.####} {row.SellVolume:0.####} {row.BuyCount} {row.SellCount}"))
        ];
    }

    private static async Task<string[]> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(IntegrationEnvironment.ConnectionString);

        return [.. await connection.QueryAsync<string>(sql)];
    }

    [TestCase(typeof(TransientExchangeException))]
    [TestCase(typeof(ExchangeAnswerUnusableException))]
    public async Task A_day_whose_file_cannot_be_read_is_marked_so_an_older_day_goes_on_and_it_is_asked_again_a_day_later(Type failure)
    {
        _failures[Yesterday] = (Exception)Activator.CreateInstance(failure, "The file broke.", null)!;
        _files[("SOLUSDT", Yesterday.AddDays(-1))] = [Bought(Midnight.AddDays(-1).AddHours(9), price: 58m, size: 1m)];

        RebuildTradePriceDayResult first = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt);
        RebuildTradePriceDayResult second = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt.AddHours(1));
        RebuildTradePriceDayResult third = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt.AddHours(2));
        string[] marked = await QueryAsync("SELECT to_char(day, 'DD.MM') || ' ' || state FROM trade_price_archive_days ORDER BY day");
        _failures.Remove(Yesterday);
        _files[("SOLUSDT", Yesterday)] = [Bought(Midnight.AddHours(9), price: 58m, size: 1m)];
        RebuildTradePriceDayResult dayLater = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt.AddHours(25));

        Assert.Multiple(() =>
        {
            Assert.That(
                new[] { first, second, third, dayLater },
                Is.EqualTo(
                    new[]
                    {
                        RebuildTradePriceDayResult.Unreadable, RebuildTradePriceDayResult.Rebuilt, RebuildTradePriceDayResult.NothingLeft,
                        RebuildTradePriceDayResult.Rebuilt
                    }));
            Assert.That(marked, Is.EqualTo(new[] { "12.12 Rebuilt", "13.12 Unreadable" }));
            // A day later 14.12 is due as well, not published yet: 13.12 is asked again after it.
            Assert.That(_asked, Is.EqualTo(new[] { Yesterday, Yesterday.AddDays(-1), Yesterday.AddDays(1), Yesterday }));
        });
    }

    [Test]
    public async Task A_contract_that_trades_since_a_day_is_not_asked_for_the_days_before_it()
    {
        for (DateOnly day = Yesterday; day >= new DateOnly(year: 2026, month: 11, day: 20); day = day.AddDays(-1))
        {
            _files[("NEWUSDT", day)] = [Bought(new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(9), price: 1m, size: 1m)];
        }

        var results = new List<RebuildTradePriceDayResult>();

        while (results.Count < 30 && (results.Count == 0 || results[^1] != RebuildTradePriceDayResult.NothingLeft))
        {
            results.Add(await RebuildAsync(Young, Yesterday.AddDays(-89), RequestedAt));
        }

        Assert.Multiple(() =>
        {
            Assert.That(_asked, Is.EqualTo(Enumerable.Range(start: 0, count: 13).Select(back => Yesterday.AddDays(-back))));
            Assert.That(results.Count(result => result == RebuildTradePriceDayResult.Rebuilt), Is.EqualTo(13));
        });
    }

    [Test]
    public async Task A_pair_of_spot_has_each_day_before_it_traded_asked_once_and_marked_without_an_archive()
    {
        // The pair trades since 01.12; it is 14.12, and the history goes 90 days back, to 15.09.
        var listed = new DateOnly(year: 2026, month: 12, day: 1);
        DateOnly from = Yesterday.AddDays(-89);

        for (DateOnly day = listed; day <= Yesterday; day = day.AddDays(1))
        {
            _files[("FRESHUSDT", day)] = [Bought(new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(9), price: 1m, size: 1m)];
        }

        var results = new List<RebuildTradePriceDayResult>();

        while (results.Count < 200 && (results.Count == 0 || results[^1] != RebuildTradePriceDayResult.NothingLeft))
        {
            results.Add(await RebuildAsync(YoungSpot, from, RequestedAt));
        }

        int asked = _asked.Count;
        RebuildTradePriceDayResult again = await RebuildAsync(YoungSpot, from, RequestedAt.AddHours(1));
        string[] marked = await QueryAsync("SELECT state || ' ' || count(*) FROM trade_price_archive_days GROUP BY state ORDER BY state");

        Assert.Multiple(() =>
        {
            Assert.That(from, Is.EqualTo(new DateOnly(year: 2026, month: 9, day: 15)));
            Assert.That(results.Count(result => result == RebuildTradePriceDayResult.Rebuilt), Is.EqualTo(13));
            Assert.That(results.Count(result => result == RebuildTradePriceDayResult.NoArchive), Is.EqualTo(77));
            Assert.That(_asked.Take(asked).Distinct().Count(), Is.EqualTo(90));
            Assert.That(_asked.Take(asked).Count(day => day < listed), Is.EqualTo(77));
            Assert.That(marked, Is.EqualTo(new[] { "NoArchive 77", "Rebuilt 13" }));
            Assert.That(again, Is.EqualTo(RebuildTradePriceDayResult.NothingLeft));
            Assert.That(_asked, Has.Count.EqualTo(asked));
        });
    }

    [Test]
    public async Task A_day_whose_archive_is_not_published_yet_is_asked_again_at_the_next_command_while_an_older_day_goes_on()
    {
        _files[("SOLUSDT", Yesterday.AddDays(-1))] = [Bought(Midnight.AddDays(-1).AddHours(9), price: 58m, size: 1m)];

        RebuildTradePriceDayResult first = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt);
        RebuildTradePriceDayResult second = await RebuildAsync(Sol, Yesterday.AddDays(-1), RequestedAt.AddHours(1));

        string[] marked = await QueryAsync("SELECT to_char(day, 'DD.MM') || ' ' || state FROM trade_price_archive_days");
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(RebuildTradePriceDayResult.Rebuilt));
            Assert.That(second, Is.EqualTo(RebuildTradePriceDayResult.NothingLeft));
            Assert.That(_asked, Is.EqualTo(new[] { Yesterday, Yesterday.AddDays(-1), Yesterday }));
            Assert.That(marked, Is.EqualTo(new[] { "12.12 Rebuilt" }));
        });
    }

    [Test]
    public async Task A_day_whose_stream_broke_is_rebuilt_whole_from_its_archive_with_its_hours_day_and_coverage()
    {
        // The stream was silent from 10:00 to 10:20 and saw a minute of 12:00 otherwise than the archive; 12.12 is another day.
        await StreamAsync(Midnight.AddHours(9).AddMinutes(59), price: 58.10m, buyVolume: 1m);
        await StreamAsync(Midnight.AddHours(12), price: 59m, buyVolume: 7m);
        await StreamAsync(Midnight.AddHours(-1), price: 57m, buyVolume: 1m);
        await _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(
                new AddTradePriceCoverageCommand(
                    [
                        new CoveredMinutes(Sol.Id, Midnight.AddHours(-1), Midnight.AddHours(10)),
                        new CoveredMinutes(Sol.Id, Midnight.AddHours(10).AddMinutes(20), Midnight.AddDays(1))
                    ]),
                CancellationToken.None);
        await _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new BuildTradePricePeriodCommand(TradePricePeriod.Hour, Midnight.AddHours(12)), CancellationToken.None);
        _files[("SOLUSDT", Yesterday)] =
        [
            Bought(Midnight.AddHours(9).AddMinutes(59).AddSeconds(30), price: 58.10m, size: 1m),
            Sold(Midnight.AddHours(10).AddMinutes(5).AddSeconds(10), price: 58m, size: 3m),
            Bought(Midnight.AddHours(10).AddMinutes(19).AddSeconds(59), price: 58.05m, size: 0.5m),
            Bought(Midnight.AddHours(10).AddMinutes(20).AddSeconds(1), price: 58.20m, size: 2m),
            Sold(Midnight.AddHours(12), price: 59m, size: 4m)
        ];

        RebuildTradePriceDayResult result = await RebuildAsync(Sol, Yesterday, RequestedAt);

        string[] minutes = await RowsAsync("trade_price_minutes", "minute");
        string[] hours = await RowsAsync("trade_price_hours", "hour");
        string[] days = await RowsAsync("trade_price_days", "day", "dd.MM");
        string[] coverage = await QueryAsync("SELECT to_char(from_time, 'DD.MM HH24:MI') || '-' || to_char(to_time, 'DD.MM HH24:MI') FROM trade_price_coverage");
        string[] marked = await QueryAsync("SELECT to_char(day, 'DD.MM') || ' ' || state FROM trade_price_archive_days");
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(RebuildTradePriceDayResult.Rebuilt));
            Assert.That(
                minutes,
                Is.EqualTo(
                    new[]
                    {
                        "12.12 23:00 57 1 0 1 0",
                        "13.12 09:59 58.1 1 0 1 0",
                        "13.12 10:05 58 0 3 0 1",
                        "13.12 10:19 58.05 0.5 0 1 0",
                        "13.12 10:20 58.2 2 0 1 0",
                        "13.12 12:00 59 0 4 0 1"
                    }));
            Assert.That(
                hours,
                Is.EqualTo(
                    new[]
                    {
                        "13.12 09:00 58.1 1 0 1 0", "13.12 10:00 58 0 3 0 1", "13.12 10:00 58.05 0.5 0 1 0", "13.12 10:00 58.2 2 0 1 0",
                        "13.12 12:00 59 0 4 0 1"
                    }));
            Assert.That(
                days,
                Is.EqualTo(new[] { "13.12 58 0 3 0 1", "13.12 58.05 0.5 0 1 0", "13.12 58.1 1 0 1 0", "13.12 58.2 2 0 1 0", "13.12 59 0 4 0 1" }));
            Assert.That(coverage, Is.EqualTo(new[] { "12.12 23:00-14.12 00:00" }));
            Assert.That(marked, Is.EqualTo(new[] { "13.12 Rebuilt" }));
        });
    }

    [Test]
    public async Task A_day_without_an_archive_two_days_after_its_end_is_marked_and_not_asked_again_and_its_stream_minutes_stay()
    {
        await StreamAsync(Midnight.AddDays(-2).AddHours(9), price: 58m, buyVolume: 1m);

        RebuildTradePriceDayResult first = await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt);
        RebuildTradePriceDayResult second = await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt.AddHours(1));

        string[] marked = await QueryAsync("SELECT to_char(day, 'DD.MM') || ' ' || state FROM trade_price_archive_days");
        string[] minutes = await RowsAsync("trade_price_minutes", "minute");
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(RebuildTradePriceDayResult.NoArchive));
            Assert.That(second, Is.EqualTo(RebuildTradePriceDayResult.NothingLeft));
            Assert.That(_asked, Is.EqualTo(new[] { Yesterday, Yesterday.AddDays(-1), Yesterday.AddDays(-2), Yesterday, Yesterday.AddDays(-1) }));
            Assert.That(marked, Is.EqualTo(new[] { "11.12 NoArchive" }));
            Assert.That(minutes, Is.EqualTo(new[] { "11.12 09:00 58 1 0 1 0" }));
        });
    }

    [Test]
    public async Task The_days_are_read_from_yesterday_back_one_file_a_command()
    {
        for (var back = 0; back < 3; back++)
        {
            _files[("SOLUSDT", Yesterday.AddDays(-back))] = [Bought(Midnight.AddDays(-back).AddHours(9), price: 58m, size: 1m)];
        }

        RebuildTradePriceDayResult[] results =
        [
            await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt),
            await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt),
            await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt),
            await RebuildAsync(Sol, Yesterday.AddDays(-2), RequestedAt)
        ];

        Assert.Multiple(() =>
        {
            Assert.That(
                results,
                Is.EqualTo(
                    new[]
                    {
                        RebuildTradePriceDayResult.Rebuilt, RebuildTradePriceDayResult.Rebuilt, RebuildTradePriceDayResult.Rebuilt,
                        RebuildTradePriceDayResult.NothingLeft
                    }));
            Assert.That(_asked, Is.EqualTo(new[] { Yesterday, Yesterday.AddDays(-1), Yesterday.AddDays(-2) }));
        });
    }

    [Test]
    public async Task A_fill_of_an_order_that_comes_far_out_of_the_order_of_the_file_leaves_the_order_as_large_as_it_was()
    {
        DateTimeOffset time = Midnight.AddHours(10).AddMilliseconds(312);
        _files[("SOLUSDT", Yesterday)] =
        [
            Bought(time, price: 50m, size: 400m),
            Bought(time.AddSeconds(20), price: 50m, size: 1m),
            Bought(time, price: 50m, size: 250m)
        ];

        await RebuildAsync(Sol, Yesterday, RequestedAt);

        Assert.That(await QueryAsync("SELECT turnover::text FROM large_trades"), Is.EqualTo(new[] { "20000" }));
    }

    [Test]
    public async Task The_trades_of_one_side_at_one_millisecond_of_the_archive_make_one_large_order()
    {
        // 1765620067.312 of the file: 13.12.2025 10:01:07.312.
        var time = DateTimeOffset.FromUnixTimeMilliseconds(1765620067312);
        var day = new DateOnly(year: 2025, month: 12, day: 13);
        _files[("SOLUSDT", day)] =
        [
            Bought(time, price: 50m, size: 240m),
            Bought(time, price: 50m, size: 180m),
            Bought(time, price: 50m, size: 80m),
            Sold(time, price: 50m, size: 199.8m)
        ];

        await RebuildAsync(Sol, day, new DateTimeOffset(year: 2025, month: 12, day: 14, hour: 3, minute: 0, second: 0, TimeSpan.Zero));

        Assert.That(
            await QueryAsync("SELECT to_char(time, 'DD.MM.YYYY HH24:MI:SS.MS') || ' ' || side || ' ' || volume || ' ' || turnover || ' ' || fills FROM large_trades"),
            Is.EqualTo(new[] { "13.12.2025 10:01:07.312 Buy 500 25000 3" }));
    }
}