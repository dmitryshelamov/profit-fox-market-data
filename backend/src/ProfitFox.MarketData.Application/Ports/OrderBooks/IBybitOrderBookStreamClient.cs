using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     The order books of the linear contracts of Bybit as its stream tells them: a snapshot after the subscription, then the changes.
///     The raw messages are not kept: what the stream did not tell is never known.
/// </summary>
public interface IBybitOrderBookStreamClient
{
    /// <summary>
    ///     Subscribes to the books of <paramref name="depth" /> levels a side of the linear contracts with <paramref name="symbols" />.
    ///     From then on <paramref name="updated" /> gets every snapshot and change of them Bybit tells, until the subscription is
    ///     disposed. The connection is restored by the client itself: <paramref name="lost" /> gets the symbols whose books are not heard
    ///     from that moment on, and <paramref name="restored" /> gets them once they are subscribed to again; a book is whole again with
    ///     the snapshot Bybit sends then.
    /// </summary>
    /// <exception cref="TransientExchangeException">Bybit cannot be reached or refused the subscription; nothing stays subscribed.</exception>
    Task<IBybitOrderBookSubscription> SubscribeAsync(
        int depth,
        IReadOnlyCollection<string> symbols,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored,
        CancellationToken cancellationToken);
}