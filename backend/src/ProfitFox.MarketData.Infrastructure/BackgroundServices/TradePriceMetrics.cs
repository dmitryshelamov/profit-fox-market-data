using System.Diagnostics.Metrics;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the collection of trades by price and of its archive, the meter <c>ProfitFox.TradePrice</c>.
/// </summary>
internal sealed class TradePriceMetrics
{
    public const string MeterName = "ProfitFox.TradePrice";

    public TradePriceMetrics(IMeterFactory meters)
    {
        Meter meter = meters.Create(MeterName);
        meter.CreateCounter<long>("profitfox.tradeprice.save.failures", "{save}");
        meter.CreateCounter<long>("profitfox.tradeprice.archive.days", "{day}");
        meter.CreateCounter<long>("profitfox.tradeprice.archive.bytes", "By");
    }
}