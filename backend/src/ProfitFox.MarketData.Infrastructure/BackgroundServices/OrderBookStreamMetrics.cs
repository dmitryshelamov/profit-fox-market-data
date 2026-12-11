using System.Diagnostics.Metrics;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the collection of order books, the meter <c>ProfitFox.OrderBook</c>: the messages of the stream
///     (<c>profitfox.bybit.orderbook.messages</c>), the books to rebuild after they were lost or found crossed
///     (<c>profitfox.bybit.orderbook.resyncs</c>), how late a message is handled after Bybit sent it (<c>profitfox.bybit.orderbook.lag</c>,
///     in seconds) and how many books are collected now (<c>profitfox.bybit.orderbook.books</c>).
/// </summary>
internal sealed class OrderBookStreamMetrics
{
    public const string MeterName = "ProfitFox.OrderBook";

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
        _lag = meter.CreateHistogram<double>("profitfox.bybit.orderbook.lag", "s");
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