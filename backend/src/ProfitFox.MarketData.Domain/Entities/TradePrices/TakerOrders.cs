using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     The taker orders of the collected instruments: the trades of an instrument of one side made at one millisecond are the fills of
///     one order, as the exchange tells them. Two orders of one side at one millisecond are taken for one. An order is taken once its
///     second of UTC has ended; a fill that comes later gives the whole order again at the next take, so storage replaces it. An order is
///     forgotten ten seconds after its time. Not safe from several threads at once.
/// </summary>
public sealed class TakerOrders : AggregateRoot
{
    private static readonly TimeSpan Forget = TimeSpan.FromSeconds(10);

    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Time, TradeSide Side), Order> _orders = [];

    private TakerOrders()
    {
    }

    /// <summary>
    ///     No order yet.
    /// </summary>
    public static TakerOrders Create()
    {
        return new TakerOrders();
    }

    /// <summary>
    ///     Counts a fill of <paramref name="size" /> at <paramref name="price" /> made at <paramref name="time" /> into its order;
    ///     <paramref name="bought" /> when the buyer started it.
    /// </summary>
    public void Count(Guid instrumentId, DateTimeOffset time, decimal price, decimal size, bool bought)
    {
        var millisecond = new DateTimeOffset(time.UtcTicks - time.UtcTicks % TimeSpan.TicksPerMillisecond, TimeSpan.Zero);
        (Guid, DateTimeOffset, TradeSide) key = (instrumentId, millisecond, bought ? TradeSide.Buy : TradeSide.Sell);

        if (!_orders.TryGetValue(key, out Order? order))
        {
            _orders[key] = order = new Order();
        }

        order.Add(price, size);
    }

    /// <summary>
    ///     The orders whose second ended by <paramref name="now" /> and that changed since the last take, of a turnover of
    ///     <paramref name="minTurnover" /> or more; the smaller ones are left out.
    /// </summary>
    public IReadOnlyList<LargeTrade> Take(DateTimeOffset now, decimal minTurnover)
    {
        var second = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
        var taken = new List<LargeTrade>();

        foreach (((Guid instrumentId, DateTimeOffset time, TradeSide side), Order order) in _orders.Where(order => order.Key.Time < second && order.Value.Changed))
        {
            order.Changed = false;

            if (order.Turnover >= minTurnover)
            {
                taken.Add(new LargeTrade(instrumentId, time, side, order.Turnover / order.Volume, order.Volume, order.Turnover, order.Fills));
            }
        }

        foreach ((Guid, DateTimeOffset, TradeSide) key in _orders.Keys.Where(key => key.Time < now - Forget).ToArray())
        {
            _orders.Remove(key);
        }

        return taken;
    }

    /// <summary>
    ///     The orders of the instrument of a turnover of <paramref name="minTurnover" /> or more counted since they were last taken, or
    ///     never taken: the ones whose second goes on and the ones a late fill changed.
    /// </summary>
    public IReadOnlyList<LargeTrade> Pending(Guid instrumentId, decimal minTurnover)
    {
        return
        [
            .. _orders.Where(order => order.Key.InstrumentId == instrumentId && order.Value.Changed && order.Value.Turnover >= minTurnover)
                .Select(order => new LargeTrade(
                    instrumentId,
                    order.Key.Time,
                    order.Key.Side,
                    order.Value.Turnover / order.Value.Volume,
                    order.Value.Volume,
                    order.Value.Turnover,
                    order.Value.Fills))
        ];
    }

    // The fills of one order so far.
    private sealed class Order
    {
        public decimal Volume { get; private set; }

        public decimal Turnover { get; private set; }

        public int Fills { get; private set; }

        public bool Changed { get; set; }

        public void Add(decimal price, decimal size)
        {
            Volume += size;
            Turnover += price * size;
            Fills++;
            Changed = true;
        }
    }
}