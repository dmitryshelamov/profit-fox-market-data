using Bybit.Net.Interfaces.Clients;

using Microsoft.Extensions.Logging;

using ProfitFox.MarketData.Application.Ports.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The order books of the linear contracts of Bybit from the topic <c>orderbook</c> of its public stream.
/// </summary>
internal sealed class BybitOrderBookStreamClient(IBybitSocketClient bybit, ILogger<BybitOrderBookStreamClient> logger) : IBybitOrderBookStreamClient
{
    public Task<IBybitOrderBookSubscription> SubscribeAsync(
        int depth,
        IReadOnlyCollection<string> symbols,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored,
        CancellationToken cancellationToken)
    {
        _ = (bybit, logger);

        throw new NotImplementedException();
    }
}