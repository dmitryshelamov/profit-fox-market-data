using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using OpenTelemetry;
using OpenTelemetry.Metrics;

using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Observability;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class OrderBookStreamMetricsTests
{
    // The upper bounds of the buckets of the lag, in seconds, the last one with no bound.
    private static readonly double[] LagBounds = [0.025, 0.05, 0.1, 0.15, 0.2, 0.3, 0.5, 0.75, 1, 1.5, 2, 3, 5, 10, 30, double.PositiveInfinity];

    [Test]
    public void The_lag_is_pushed_in_buckets_from_tens_of_milliseconds_to_tens_of_seconds()
    {
        var exporter = new BucketsExporter();
        // The provider owns the reader and ends it.
        var reader = new BaseExportingMetricReader(exporter);
        using ServiceProvider services = Services(reader);
        var metrics = new OrderBookStreamMetrics(services.GetRequiredService<IMeterFactory>());

        metrics.Received(TimeSpan.FromMilliseconds(151));
        metrics.Received(TimeSpan.FromMilliseconds(171));
        metrics.Received(TimeSpan.FromSeconds(5.1));
        reader.Collect();

        Assert.Multiple(() =>
        {
            Assert.That(exporter.Buckets.Select(bucket => bucket.Bound), Is.EqualTo(LagBounds));
            Assert.That(
                exporter.Buckets.Where(bucket => bucket.Count > 0),
                Is.EqualTo(new[] { (0.2, 2L), (10.0, 1L) }));
        });
    }

    // The app as it pushes the metrics, with one more reader that hands them to the test. The receiver is a port of this machine where
    // nothing listens.
    private static ServiceProvider Services(MetricReader reader)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Metrics:OtlpEndpoint"] = "http://127.0.0.1:9/v1/metrics" })
            .Build();
        IServiceCollection services = new ServiceCollection().AddLogging().AddMetrics();
        MetricsRegistrar.Configure(configuration, services);
        services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddReader(reader));
        ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<MeterProvider>();

        return provider;
    }

    // Keeps the buckets of the lag as the exporters of the app see them: the bound of each and how many values it holds.
    private sealed class BucketsExporter : BaseExporter<Metric>
    {
        public List<(double Bound, long Count)> Buckets { get; } = [];

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (Metric metric in batch)
            {
                if (metric.Name != "profitfox.bybit.orderbook.lag")
                {
                    continue;
                }

                foreach (ref readonly MetricPoint point in metric.GetMetricPoints())
                {
                    foreach (HistogramBucket bucket in point.GetHistogramBuckets())
                    {
                        Buckets.Add((bucket.ExplicitBound, bucket.BucketCount));
                    }
                }
            }

            return ExportResult.Success;
        }
    }
}