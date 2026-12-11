using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     The order books of the spot pairs of Bybit on request: the book of a pair is not collected, so it is asked for when it is read.
/// </summary>
public interface IBybitOrderBookClient
{
    /// <summary>
    ///     The book of the spot pair with <paramref name="symbol" />, <see cref="Depth" /> levels a side; a book asked for less than
    ///     five seconds before is given again without asking Bybit.
    /// </summary>
    /// <exception cref="ExchangePausedException">Bybit limited the requests.</exception>
    /// <exception cref="TransientExchangeException">Bybit did not answer after the retries.</exception>
    /// <exception cref="HttpRequestException">Bybit refused the request.</exception>
    Task<BybitOrderBookSnapshot> GetSpotAsync(string symbol, CancellationToken cancellationToken);

    /// <summary>
    ///     The levels a side a book is asked for with: the most Bybit gives.
    /// </summary>
    const int Depth = 1000;
}