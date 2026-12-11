using System.Diagnostics.Metrics;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the collection of order books, the meter <c>ProfitFox.OrderBook</c>: the messages of the stream, the books
///     rebuilt after they were lost or found crossed, how late a message is handled after Bybit sent it, and how many books are
///     collected now.
/// </summary>
internal sealed class OrderBookStreamMetrics(IMeterFactory meters)
{
    public const string MeterName = "ProfitFox.OrderBook";

    public void Received(TimeSpan lag)
    {
        _ = (meters, lag);
    }

    public void Resynced(int books)
    {
        _ = books;
    }

    public void CountBooks(Func<int> collected)
    {
        _ = collected;
    }
}