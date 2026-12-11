using Bybit.Net.Interfaces.Clients;

using ProfitFox.MarketData.Application.Ports.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The order books of the spot pairs of Bybit from <c>GET /v5/market/orderbook</c>.
/// </summary>
internal sealed class BybitOrderBookClient(IBybitRestClient bybit, BybitRequestGate gate, TimeProvider time) : IBybitOrderBookClient
{
    public Task<BybitOrderBookSnapshot> GetSpotAsync(string symbol, CancellationToken cancellationToken)
    {
        _ = (bybit, gate, time);

        throw new NotImplementedException();
    }
}