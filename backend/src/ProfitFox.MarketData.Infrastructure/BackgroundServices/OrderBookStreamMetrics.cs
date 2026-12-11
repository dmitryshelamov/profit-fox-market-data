using System.Diagnostics.Metrics;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the collection of order books, the meter <c>ProfitFox.OrderBook</c>: the messages of the stream
///     (<c>profitfox.bybit.orderbook.messages</c>), the books to rebuild after they were lost or found crossed
///     (<c>profitfox.bybit.orderbook.resyncs</c>), how late a message is handled after Bybit sent it (<c>profitfox.bybit.orderbook.lag</c>,
///     in seconds, in buckets from 25 milliseconds to 30 seconds) and how many books are collected now
///     (<c>profitfox.bybit.orderbook.books</c>).
/// </summary>
internal sealed class OrderBookStreamMetrics
{
    public const string MeterName = "ProfitFox.OrderBook";

    // The bounds of the buckets of the lag, in seconds: fine around the usual lag of tens to hundreds of milliseconds, so a quantile
    // of the buckets tells it, and on to tens of seconds for the stalls. The default bounds of OpenTelemetry start at 0, 5 and 10.
    private static readonly double[] LagBounds = [0.025, 0.05, 0.1, 0.15, 0.2, 0.3, 0.5, 0.75, 1, 1.5, 2, 3, 5, 10, 30];

    private readonly Counter<long> _messages;
    private readonly Counter<long> _resyncs;
    private readonly Histogram<double> _lag;

    // None until the collection tells how to count its books.
    private Func<int> _collected = () => 0;

    public OrderBookStreamMetrics(IMeterFactory meters)
    {
        Meter meter = meters.Create(MeterName);
        _messages = meter.CreateCounter<long>("profitfox.bybit.orderbook.messages", "{message}");
        _resyncs = meter.CreateCounter<long>("profitfox.bybit.orderbook.resyncs", "{book}");
        _lag = meter.CreateHistogram(
            "profitfox.bybit.orderbook.lag",
            "s",
            description: null,
            tags: null,
            new InstrumentAdvice<double> { HistogramBucketBoundaries = LagBounds });
        meter.CreateObservableGauge("profitfox.bybit.orderbook.books", () => _collected(), "{book}");
    }

    /// <summary>
    ///     A message of the stream was handled <paramref name="lag" /> after Bybit sent it.
    /// </summary>
    public void Received(TimeSpan lag)
    {
        _messages.Add(1);
        _lag.Record(lag.TotalSeconds);
    }

    /// <summary>
    ///     So many collected books were lost or found crossed and wait for a new snapshot.
    /// </summary>
    public void Resynced(int books)
    {
        if (books > 0)
        {
            _resyncs.Add(books);
        }
    }

    /// <summary>
    ///     How to count the books collected now, each time the metrics are read.
    /// </summary>
    public void CountBooks(Func<int> collected)
    {
        _collected = collected;
    }
}