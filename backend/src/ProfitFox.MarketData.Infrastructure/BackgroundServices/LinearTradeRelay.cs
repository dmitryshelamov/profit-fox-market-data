using ProfitFox.MarketData.Application.Ports.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Passes the trades of the linear contracts the stream of candles hears on to the collection of order books, which listens once it
///     starts; until then they go nowhere.
/// </summary>
internal sealed class LinearTradeRelay : IBybitLinearTradeListener
{
    private Action<BybitLinearTrade>? _listener;

    public void Traded(BybitLinearTrade trade)
    {
        _listener?.Invoke(trade);
    }

    /// <summary>
    ///     From now on every trade goes to <paramref name="listener" />.
    /// </summary>
    public void Listen(Action<BybitLinearTrade> listener)
    {
        _listener = listener;
    }
}