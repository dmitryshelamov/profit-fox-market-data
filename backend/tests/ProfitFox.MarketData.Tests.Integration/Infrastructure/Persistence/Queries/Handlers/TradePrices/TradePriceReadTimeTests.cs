using System.Diagnostics;

using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     How long the reads of the page take on data of the size the market gives: three days of minutes of the size of BTCUSDT, about
///     500 000 rows a day, and a day of SOLUSDT, about 36 000 rows, with their hours and days built as the stream builds them. The times
///     go to decision 8 of the design; the target on the server is 0.3 s for SOLUSDT and 1.5 s for BTCUSDT. It stores 1.5 million rows,
///     so it runs only when asked for.
/// </summary>
[TestFixture]
[Explicit("Stores 1.5 million rows to time the reads; run it by hand.")]
public class TradePriceReadTimeTests
{
    [OneTimeSetUp]
    public async Task StoreAsync()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync([Btc, Sol], CancellationToken.None);

        for (var day = 0; day < 3; day++)
        {
            await SaveDayAsync(Btc, First.AddDays(day), prices: 348, start: 90_000m, tick: 0.1m, drift: 0.5m);
        }

        await SaveDayAsync(Sol, First.AddDays(2), prices: 25, start: 58m, tick: 0.01m, drift: 0.002m);
    }

    [OneTimeTearDown]
    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset First = new DateTimeOffset(year: 2026, month: 12, day: 10, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private ServiceProvider _services = null!;

    // A day of minutes, each with prices a tick apart from a start that drifts by the minute; its hours and the day built.
    private async Task SaveDayAsync(Instrument instrument, DateTimeOffset day, int prices, decimal start, decimal tick, decimal drift)
    {
        TradePriceMinute[] minutes =
        [
            .. Enumerable.Range(start: 0, count: 1440)
                .Select(minute => new TradePriceMinute(
                    instrument.Id,
                    day.AddMinutes(minute),
                    [
                        .. Enumerable.Range(start: 0, prices)
                            .Select(price => new TradePriceRow(
                                start + minute % 720 * drift + price * tick,
                                buyVolume: 0.003m,
                                sellVolume: 0.002m,
                                buyCount: 2,
                                sellCount: 1))
                    ]))
        ];

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITradePriceMinuteRepository>().SaveAsync(minutes, CancellationToken.None);
        ITradePricePeriodRepository periods = scope.ServiceProvider.GetRequiredService<ITradePricePeriodRepository>();

        for (var hour = 0; hour < 24; hour++)
        {
            await periods.BuildAsync(TradePricePeriod.Hour, day.AddHours(hour), CancellationToken.None);
        }

        await periods.BuildAsync(TradePricePeriod.Day, day, CancellationToken.None);
    }

    // The best of three reads, after one to warm up.
    private async Task<TimeSpan> TimeAsync<TResponse>(IRequest<TResponse> query)
    {
        TimeSpan best = TimeSpan.MaxValue;

        for (var read = 0; read < 4; read++)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            var watch = Stopwatch.StartNew();
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, CancellationToken.None);
            watch.Stop();

            if (read > 0 && watch.Elapsed < best)
            {
                best = watch.Elapsed;
            }
        }

        return best;
    }

    [TestCase("BTCUSDT", 10)]
    [TestCase("SOLUSDT", 0.05)]
    public async Task The_reads_of_the_page_take_this_long(string symbol, decimal step)
    {
        Instrument instrument = symbol == "BTCUSDT" ? Btc : Sol;
        DateTimeOffset end = First.AddDays(3);

        TimeSpan footprint15M =
            await TimeAsync(new GetFootprintQuery(instrument.Id, new FootprintWindow(CandleInterval.FifteenMinutes, step, end, limit: 100)));
        TimeSpan footprint1H = await TimeAsync(new GetFootprintQuery(instrument.Id, new FootprintWindow(CandleInterval.OneHour, step, end, limit: 100)));
        TimeSpan profile = await TimeAsync(new GetTradeProfileQuery(instrument.Id, new ProfileWindow(end.AddDays(-1), end, step)));

        await TestContext.Out.WriteLineAsync(
            $"{symbol}: footprint 15m x 100 {footprint15M.TotalMilliseconds:0} ms, 1h x 100 {footprint1H.TotalMilliseconds:0} ms, "
            + $"profile of a day {profile.TotalMilliseconds:0} ms");
        Assert.That(new[] { footprint15M, footprint1H, profile }, Has.All.LessThan(TimeSpan.FromSeconds(10)));
    }
}