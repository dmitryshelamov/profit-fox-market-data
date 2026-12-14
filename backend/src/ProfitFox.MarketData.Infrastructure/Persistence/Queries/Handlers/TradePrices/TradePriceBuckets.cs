using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     The candles of a read of trades by price while it sums them: the rows storage gave and the minutes the collection did not store
///     yet, each candle with its sums and, with a step, its rows of prices of that step.
/// </summary>
internal sealed class TradePriceBuckets(decimal? step)
{
    private readonly Dictionary<DateTimeOffset, Bucket> _buckets = [];

    public IEnumerable<DateTimeOffset> Times => _buckets.Keys;

    public bool IsEmpty => _buckets.Count == 0;

    public void Add(TradePriceRowDb row)
    {
        Of(row.Time!.Value).Add(row.Price, row.BuyVolume, row.SellVolume, row.BuyCount, row.SellCount);
    }

    /// <summary>
    ///     Adds the rows of a minute not stored yet to the candle that starts at <paramref name="time" />, each in its row of prices.
    /// </summary>
    public void Add(DateTimeOffset time, TradePriceMinute minute)
    {
        foreach (TradePriceRow row in minute.Rows)
        {
            decimal? price = step is { } width ? Math.Floor(row.Price / width) * width : null;
            Of(time).Add(price, row.BuyVolume, row.SellVolume, row.BuyCount, row.SellCount);
        }
    }

    /// <summary>
    ///     Whether a candle has more than <paramref name="maxRows" /> rows of prices.
    /// </summary>
    public bool HasMoreRowsThan(int maxRows)
    {
        return _buckets.Values.Any(bucket => bucket.Rows.Count > maxRows);
    }

    /// <summary>
    ///     The sums of the candle and its rows by ascending price.
    /// </summary>
    public (decimal BuyVolume, decimal SellVolume, int BuyCount, int SellCount, IReadOnlyList<TradePriceRowInternal> Rows) Candle(DateTimeOffset time)
    {
        Bucket bucket = _buckets[time];

        return (
            bucket.BuyVolume,
            bucket.SellVolume,
            (int)bucket.BuyCount,
            (int)bucket.SellCount,
            [
                .. bucket.Rows.OrderBy(row => row.Key)
                    .Select(row => new TradePriceRowInternal(row.Key, row.Value.BuyVolume, row.Value.SellVolume, (int)row.Value.BuyCount, (int)row.Value.SellCount))
            ]);
    }

    private Bucket Of(DateTimeOffset time)
    {
        if (!_buckets.TryGetValue(time, out Bucket? bucket))
        {
            _buckets[time] = bucket = new Bucket();
        }

        return bucket;
    }

    // The sums of a candle, and of each of its rows of prices.
    private sealed class Bucket
    {
        public Dictionary<decimal, Bucket> Rows { get; } = [];

        public decimal BuyVolume { get; private set; }

        public decimal SellVolume { get; private set; }

        public long BuyCount { get; private set; }

        public long SellCount { get; private set; }

        public void Add(decimal? price, decimal buyVolume, decimal sellVolume, long buyCount, long sellCount)
        {
            BuyVolume += buyVolume;
            SellVolume += sellVolume;
            BuyCount += buyCount;
            SellCount += sellCount;

            if (price is { } row)
            {
                if (!Rows.TryGetValue(row, out Bucket? sums))
                {
                    Rows[row] = sums = new Bucket();
                }

                sums.Add(price: null, buyVolume, sellVolume, buyCount, sellCount);
            }
        }
    }
}