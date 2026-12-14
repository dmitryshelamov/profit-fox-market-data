using System.Diagnostics.Metrics;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The metrics of the collection of trades by price and of its archive, the meter <c>ProfitFox.TradePrice</c>. The collection: the
///     trades counted (<c>profitfox.tradeprice.trades</c>), the minutes and their rows saved (<c>profitfox.tradeprice.minutes.saved</c>,
///     <c>profitfox.tradeprice.rows.saved</c>), the large orders saved (<c>profitfox.tradeprice.large.saved</c>), the saves that failed
///     (<c>profitfox.tradeprice.save.failures</c>) and how long after its end a minute is saved (<c>profitfox.tradeprice.minute.delay</c>,
///     in seconds). The archive: the days rebuilt (<c>profitfox.tradeprice.archive.days</c>), the bytes of its files read
///     (<c>profitfox.tradeprice.archive.bytes</c>), the days found without a file (<c>profitfox.tradeprice.archive.missing</c>) and the
///     reads that failed (<c>profitfox.tradeprice.archive.errors</c>).
/// </summary>
internal sealed class TradePriceMetrics
{
    public const string MeterName = "ProfitFox.TradePrice";

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    // The bounds of the buckets of the delay, in seconds: a minute is saved some seconds after its end, and later only after failures.
    private static readonly double[] DelayBounds = [5, 6, 7, 10, 15, 30, 60, 120, 300, 600];

    private readonly Counter<long> _trades;
    private readonly Counter<long> _minutes;
    private readonly Counter<long> _rows;
    private readonly Counter<long> _large;
    private readonly Counter<long> _failures;
    private readonly Histogram<double> _delay;
    private readonly Counter<long> _days;
    private readonly Counter<long> _bytes;
    private readonly Counter<long> _missing;
    private readonly Counter<long> _errors;

    public TradePriceMetrics(IMeterFactory meters)
    {
        Meter meter = meters.Create(MeterName);
        _trades = meter.CreateCounter<long>("profitfox.tradeprice.trades", "{trade}");
        _minutes = meter.CreateCounter<long>("profitfox.tradeprice.minutes.saved", "{minute}");
        _rows = meter.CreateCounter<long>("profitfox.tradeprice.rows.saved", "{row}");
        _large = meter.CreateCounter<long>("profitfox.tradeprice.large.saved", "{order}");
        _failures = meter.CreateCounter<long>("profitfox.tradeprice.save.failures", "{save}");
        _delay = meter.CreateHistogram(
            "profitfox.tradeprice.minute.delay",
            "s",
            description: null,
            tags: null,
            new InstrumentAdvice<double> { HistogramBucketBoundaries = DelayBounds });
        _days = meter.CreateCounter<long>("profitfox.tradeprice.archive.days", "{day}");
        _bytes = meter.CreateCounter<long>("profitfox.tradeprice.archive.bytes", "By");
        _missing = meter.CreateCounter<long>("profitfox.tradeprice.archive.missing", "{day}");
        _errors = meter.CreateCounter<long>("profitfox.tradeprice.archive.errors", "{error}");
    }

    /// <summary>
    ///     A trade of a collected instrument was counted.
    /// </summary>
    public void Traded()
    {
        _trades.Add(1);
    }

    /// <summary>
    ///     The minutes were saved at <paramref name="now" />.
    /// </summary>
    public void Saved(IReadOnlyCollection<TradePriceMinute> minutes, DateTimeOffset now)
    {
        _minutes.Add(minutes.Count);
        _rows.Add(minutes.Sum(minute => minute.Rows.Count));

        foreach (TradePriceMinute minute in minutes)
        {
            _delay.Record((now - (minute.Time + Minute)).TotalSeconds);
        }
    }

    /// <summary>
    ///     So many large orders were saved.
    /// </summary>
    public void SavedLarge(int orders)
    {
        _large.Add(orders);
    }

    /// <summary>
    ///     A save of minutes or of large orders failed.
    /// </summary>
    public void SaveFailed()
    {
        _failures.Add(1);
    }

    /// <summary>
    ///     A day was rebuilt from its archive.
    /// </summary>
    public void Rebuilt()
    {
        _days.Add(1);
    }

    /// <summary>
    ///     So many bytes of a file of the archive were read.
    /// </summary>
    public void Read(long bytes)
    {
        _bytes.Add(bytes);
    }

    /// <summary>
    ///     A day was found without an archive two days after its end.
    /// </summary>
    public void NoArchive()
    {
        _missing.Add(1);
    }

    /// <summary>
    ///     A day could not be read from the archive.
    /// </summary>
    public void ReadFailed()
    {
        _errors.Add(1);
    }
}