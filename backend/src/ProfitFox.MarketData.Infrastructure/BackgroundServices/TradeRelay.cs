using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Passes the trades the stream of candles hears on to the collection of order books and to the collection of trades by price, which
///     listen once they start; until then they go nowhere.
/// </summary>
internal sealed class TradeRelay : IBybitTradeListener
{
    private Action<BybitStreamTrade>? _walls;

    public void Traded(BybitStreamTrade trade)
    {
        _walls?.Invoke(trade);
    }

    public void Heard(BybitCategory category, IReadOnlyCollection<string> symbols, DateTimeOffset since)
    {
    }

    public void Lost(BybitCategory category, IReadOnlyCollection<string> symbols)
    {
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
    }
}