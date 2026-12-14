using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Passes the trades the stream of candles hears on to two listeners, which listen once they start; until then they go nowhere. The
///     walls of the order books get the trades of the linear contracts; the collection of trades by price gets every trade, and when the
///     trades of a symbol are heard and lost. A trade the walls fail on still goes to the collection.
/// </summary>
internal sealed class TradeRelay : IBybitTradeListener
{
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
        _collection?.Heard(category, symbols, since);
    }

    public void Lost(BybitCategory category, IReadOnlyCollection<string> symbols)
    {
        _collection?.Lost(category, symbols);
    }

    /// <summary>
    ///     From now on every trade of a linear contract goes to <paramref name="walls" />.
    /// </summary>
    public void ListenToLinear(Action<BybitStreamTrade> walls)
    {
        _walls = walls;
    }

    /// <summary>
    ///     From now on every trade, and when the trades of a symbol are heard and lost, go to <paramref name="collection" />.
    /// </summary>
    public void Listen(IBybitTradeListener collection)
    {
        _collection = collection;
    }
}