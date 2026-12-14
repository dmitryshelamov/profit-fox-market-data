using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Passes the trades the stream of candles hears on to two listeners, which listen once they start; until then the trades go nowhere.
///     The walls of the order books get the trades of the linear contracts; the collection of trades by price gets every trade, and when the
///     trades of a symbol are heard and lost. The relay keeps which symbols are heard and since when, so a collection that starts to listen
///     after the stream subscribed hears of them first. A trade the walls fail on still goes to the collection.
/// </summary>
internal sealed class TradeRelay : IBybitTradeListener
{
    private readonly Lock _lock = new Lock();

    // The symbols heard now, and since when.
    private readonly Dictionary<(BybitCategory Category, string Symbol), DateTimeOffset> _heard = [];

    private Action<BybitStreamTrade>? _walls;

    private IBybitTradeListener? _collection;

    public void Traded(BybitStreamTrade trade)
    {
        try
        {
            if (trade.Category == BybitCategory.Linear)
            {
                _walls?.Invoke(trade);
            }
        }
        finally
        {
            _collection?.Traded(trade);
        }
    }

    public void Heard(BybitCategory category, IReadOnlyCollection<string> symbols, DateTimeOffset since)
    {
        lock (_lock)
        {
            foreach (string symbol in symbols)
            {
                _heard[(category, symbol)] = since;
            }

            _collection?.Heard(category, symbols, since);
        }
    }

    public void Lost(BybitCategory category, IReadOnlyCollection<string> symbols)
    {
        lock (_lock)
        {
            foreach (string symbol in symbols)
            {
                _heard.Remove((category, symbol));
            }

            _collection?.Lost(category, symbols);
        }
    }

    /// <summary>
    ///     From now on every trade of a linear contract goes to <paramref name="walls" />.
    /// </summary>
    public void ListenToLinear(Action<BybitStreamTrade> walls)
    {
        _walls = walls;
    }

    /// <summary>
    ///     From now on every trade, and when the trades of a symbol are heard and lost, go to <paramref name="collection" />; it hears first
    ///     of the symbols heard now, a call by category and moment.
    /// </summary>
    public void Listen(IBybitTradeListener collection)
    {
        lock (_lock)
        {
            foreach (IGrouping<(BybitCategory Category, DateTimeOffset Since), string> heard in _heard.GroupBy(
                         heard => (heard.Key.Category, heard.Value),
                         heard => heard.Key.Symbol))
            {
                collection.Heard(heard.Key.Category, [.. heard], heard.Key.Since);
            }

            _collection = collection;
        }
    }
}