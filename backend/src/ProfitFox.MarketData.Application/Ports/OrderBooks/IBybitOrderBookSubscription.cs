using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     A subscription to the order books of linear contracts of Bybit; disposing it ends it.
/// </summary>
public interface IBybitOrderBookSubscription : IAsyncDisposable
{
    /// <summary>
    ///     The symbols subscribed to now.
    /// </summary>
    IReadOnlyCollection<string> Symbols { get; }

    /// <summary>
    ///     Ends the subscription of <paramref name="symbol" /> and makes it again, so Bybit sends a new snapshot of its book. The symbols
    ///     subscribed to in the same request as it go the same way: they are told lost first, and each gets a new snapshot too.
    /// </summary>
    /// <exception cref="TransientExchangeException">
    ///     Bybit refused the new subscription: the symbols of the request are no longer among <see cref="Symbols" />.
    /// </exception>
    Task ResubscribeAsync(string symbol, CancellationToken cancellationToken);
}