using System.Collections.Concurrent;

using Bybit.Net.Enums;
using Bybit.Net.Interfaces.Clients;
using Bybit.Net.Objects.Models.V5;

using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The order books of the spot pairs of Bybit from <c>GET /v5/market/orderbook</c>, through the gate of the requests to Bybit. A book
///     serves every read of its pair for five seconds from the moment it was asked for: the page of a pair reads it every five seconds, and
///     nobody needs it fresher.
/// </summary>
internal sealed class BybitOrderBookClient(IBybitRestClient bybit, BybitRequestGate gate, TimeProvider time) : IBybitOrderBookClient
{
    private static readonly TimeSpan Memory = TimeSpan.FromSeconds(5);

    // The last book of each pair, with when it was asked for.
    private readonly ConcurrentDictionary<string, (DateTimeOffset AskedAt, BybitOrderBookSnapshot Book)> _books =
        new ConcurrentDictionary<string, (DateTimeOffset AskedAt, BybitOrderBookSnapshot Book)>();

    public async Task<BybitOrderBookSnapshot> GetSpotAsync(string symbol, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();

        if (_books.TryGetValue(symbol, out (DateTimeOffset AskedAt, BybitOrderBookSnapshot Book) kept) && now - kept.AskedAt < Memory)
        {
            return kept.Book;
        }

        BybitOrderbook told = await gate.SendAsync(
            async token => BybitResponses.DataOf(
                await bybit.V5Api.ExchangeData.GetOrderbookAsync(Category.Spot, symbol, IBybitOrderBookClient.Depth, token),
                $"Bybit gave no order book of {symbol}"),
            cancellationToken);
        var book = new BybitOrderBookSnapshot(
            new DateTimeOffset(DateTime.SpecifyKind(told.Timestamp, DateTimeKind.Utc)),
            [.. told.Bids.Select(level => new OrderBookLevel(level.Price, level.Quantity))],
            [.. told.Asks.Select(level => new OrderBookLevel(level.Price, level.Quantity))]);
        _books[symbol] = (now, book);

        return book;
    }
}