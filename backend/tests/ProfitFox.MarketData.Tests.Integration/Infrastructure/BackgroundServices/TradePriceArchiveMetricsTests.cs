using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

using ProfitFox.MarketData.Application.Ports.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;
using ProfitFox.MarketData.Tests.Integration.Http;
using ProfitFox.MarketData.Tests.Integration.Time;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

using IMeterFactory = System.Diagnostics.Metrics.IMeterFactory;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the archive of trades by price through the whole way: the service, the command, the client of the archive over
///     HTTP answered by a stub, and the database.
/// </summary>
[TestFixture]
public class TradePriceArchiveMetricsTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _bybit = new StubHttpHandler();
        _time = new WatchedTimeProvider(Now);
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MarketData"] = IntegrationEnvironment.ConnectionString,
                    ["TradePriceArchive:Bybit:Enabled"] = "true",
                    ["TradePriceArchive:HistoryDays"] = "1"
                })
            .Build();
        IServiceCollection services = new ServiceCollection().AddLogging().AddMetrics().AddInfrastructure(configuration).AddSingleton<TimeProvider>(_time);
        services.AddHttpClient<IBybitTradeArchiveClient, BybitTradeArchiveClient>().ConfigurePrimaryHttpMessageHandler(() => _bybit);
        _services = services.BuildServiceProvider();
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        await _services.DisposeAsync();
        _bybit.Dispose();
    }

    // 03:00 of 14.12: the archive of 13.12 is due.
    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 12, day: 14, hour: 3, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private StubHttpHandler _bybit = null!;
    private WatchedTimeProvider _time = null!;
    private ServiceProvider _services = null!;
    private TradePriceArchiveBackgroundService? _service;

    private MetricCollector<long> Collect(string name)
    {
        return new MetricCollector<long>(_services.GetRequiredService<IMeterFactory>(), TradePriceMetrics.MeterName, name);
    }

    [Test]
    public async Task A_day_rebuilt_from_its_file_adds_one_day_and_the_bytes_of_the_answer()
    {
        DateTimeOffset day = Now.AddHours(-27);
        byte[] file = BybitTradeArchiveFiles.Linear(
            "SOLUSDT",
            [.. Enumerable.Range(start: 0, count: 2000).Select(trade => (day.AddSeconds(trade * 40), trade % 2 == 0 ? "Buy" : "Sell", 58m + trade % 50 * 0.01m, 1.5m))]);
        _bybit.RespondBytes(file);
        using MetricCollector<long> days = Collect("profitfox.tradeprice.archive.days");
        using MetricCollector<long> bytes = Collect("profitfox.tradeprice.archive.bytes");
        _service = ActivatorUtilities.CreateInstance<TradePriceArchiveBackgroundService>(_services);

        await _service.StartAsync(CancellationToken.None);

        // The reads of the file wait on the clock as well, for a minute without a byte: the round is over at the idle wait.
        while (await _time.NextWaitAsync() != TimeSpan.FromSeconds(600))
        {
        }

        Assert.Multiple(() =>
        {
            Assert.That(_bybit.Requests.Single().AbsolutePath, Is.EqualTo("/trading/SOLUSDT/SOLUSDT2026-12-13.csv.gz"));
            Assert.That(days.GetMeasurementSnapshot().Sum(measurement => measurement.Value), Is.EqualTo(1));
            Assert.That(bytes.GetMeasurementSnapshot().Sum(measurement => measurement.Value), Is.EqualTo(file.Length));
        });
    }
}