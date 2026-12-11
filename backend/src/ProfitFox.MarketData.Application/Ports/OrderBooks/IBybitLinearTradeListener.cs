namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     Hears every trade of the linear contracts of Bybit the stream of candles hears, so the walls of their books count what was filled
///     without a subscription of their own to the trades.
/// </summary>
public interface IBybitLinearTradeListener
{
    /// <summary>
    ///     Called on the threads of the stream, for every trade: it returns at once.
    /// </summary>
    void Traded(BybitLinearTrade trade);
}