using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;

namespace ProfitFox.MarketData.Application.Ports.Trades;

/// <summary>
///     Hears every trade of the spot and linear instruments of Bybit the stream of candles hears, and when their trades are heard and
///     lost, so the walls of the order books and the collection of trades by price count them without a subscription of their own.
/// </summary>
public interface IBybitTradeListener
{
    /// <summary>
    ///     Called on the threads of the stream, for every trade: it returns at once.
    /// </summary>
    void Traded(BybitStreamTrade trade);

    /// <summary>
    ///     The trades of the <paramref name="symbols" /> of <paramref name="category" /> are heard from <paramref name="since" /> on: their
    ///     subscription is in place, or its connection is back after a break.
    /// </summary>
    void Heard(BybitCategory category, IReadOnlyCollection<string> symbols, DateTimeOffset since);

    /// <summary>
    ///     The trades of the <paramref name="symbols" /> of <paramref name="category" /> are not heard from now on: their connection broke.
    /// </summary>
    void Lost(BybitCategory category, IReadOnlyCollection<string> symbols);
}