using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     The minutes by price of the collected instruments while they go on: the trades of each minute of UTC summed by the price they were
///     made at, as the exchange told it. A minute is closed, for every instrument at once, once <c>late</c> has passed after its end: a
///     trade that comes later than that is not counted, so a closed minute never changes. Not safe from several threads at once.
/// </summary>
public sealed class TradePriceMinutes : AggregateRoot
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly TimeSpan _late;

    // The rows of the minutes that go on, by instrument and minute, each by price.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Minute), Dictionary<decimal, Sums>> _open = [];

    // The minutes before this one are closed.
    private DateTimeOffset _closedBefore = DateTimeOffset.MinValue;

    private TradePriceMinutes(TimeSpan late)
    {
        _late = late;
    }

    /// <summary>
    ///     No minute yet; a minute is closed <paramref name="late" /> after its end, and the minutes before
    ///     <paramref name="closedBefore" /> are closed already.
    /// </summary>
    public static TradePriceMinutes Create(TimeSpan late, DateTimeOffset closedBefore)
    {
        return new TradePriceMinutes(late);
    }

    /// <summary>
    ///     Counts a trade of <paramref name="size" /> at <paramref name="price" /> made at <paramref name="time" /> into its minute;
    ///     <paramref name="bought" /> when the buyer started it. False when its minute is closed already: the trade is not counted.
    /// </summary>
    public bool Count(Guid instrumentId, DateTimeOffset time, decimal price, decimal size, bool bought)
    {
        DateTimeOffset minute = MinuteRange.StartOfMinute(time);

        if (minute < _closedBefore)
        {
            return false;
        }

        if (!_open.TryGetValue((instrumentId, minute), out Dictionary<decimal, Sums>? rows))
        {
            _open[(instrumentId, minute)] = rows = [];
        }

        if (!rows.TryGetValue(price, out Sums? sums))
        {
            rows[price] = sums = new Sums(price);
        }

        sums.Count(size, bought);

        return true;
    }

    /// <summary>
    ///     Closes the minutes that ended <c>late</c> or more before <paramref name="now" /> and gives those of them with a trade, a row
    ///     a price by ascending price.
    /// </summary>
    public IReadOnlyList<TradePriceMinute> Close(DateTimeOffset now)
    {
        DateTimeOffset closedBefore = MinuteRange.StartOfMinute(now - _late);

        if (closedBefore <= _closedBefore)
        {
            return [];
        }

        _closedBefore = closedBefore;
        var closed = new List<TradePriceMinute>();

        foreach ((Guid InstrumentId, DateTimeOffset Minute) key in _open.Keys.Where(key => key.Minute < closedBefore).ToArray())
        {
            closed.Add(new TradePriceMinute(key.InstrumentId, key.Minute, [.. _open[key].Values.OrderBy(sums => sums.Price).Select(sums => sums.ToRow())]));
            _open.Remove(key);
        }

        return closed;
    }

    /// <summary>
    ///     The minutes of the instrument that go on, with the rows counted so far, a row a price by ascending price.
    /// </summary>
    public IReadOnlyList<TradePriceMinute> Open(Guid instrumentId)
    {
        return
        [
            .. _open.Where(minute => minute.Key.InstrumentId == instrumentId)
                .Select(minute => new TradePriceMinute(
                    instrumentId,
                    minute.Key.Minute,
                    [.. minute.Value.Values.OrderBy(sums => sums.Price).Select(sums => sums.ToRow())]))
        ];
    }

    // The trades of one price of a minute.
    private sealed class Sums(decimal price)
    {
        private decimal _buyVolume;
        private decimal _sellVolume;
        private int _buyCount;
        private int _sellCount;

        public decimal Price { get; } = price;

        public void Count(decimal size, bool bought)
        {
            if (bought)
            {
                _buyVolume += size;
                _buyCount++;
            }
            else
            {
                _sellVolume += size;
                _sellCount++;
            }
        }

        public TradePriceRow ToRow()
        {
            return new TradePriceRow(Price, _buyVolume, _sellVolume, _buyCount, _sellCount);
        }
    }
}