using Bybit.Net.Interfaces.Clients;
using Bybit.Net.Objects.Models.V5;

using CryptoExchange.Net.Objects;
using CryptoExchange.Net.Objects.Sockets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The order books of the linear contracts of Bybit from the topic <c>orderbook.{depth}.{symbol}</c> of its public stream: a snapshot
///     after a subscription, then the changes, 1000 levels a side every 200 ms; a change with the update id 1, which Bybit sends after its
///     own service restarted, is a snapshot too. CryptoExchange.Net reconnects and subscribes again, and Bybit then sends a new snapshot;
///     it tells nothing of the time in between. The books have a client of the sockets of their own, so their connections carry nothing
///     else.
/// </summary>
internal sealed class BybitOrderBookStreamClient(
    [FromKeyedServices(BybitRegistrar.OrderBookSockets)] IBybitSocketClient bybit,
    ILogger<BybitOrderBookStreamClient> logger) : IBybitOrderBookStreamClient
{
    // A change with this update id comes after the service of Bybit restarted, and holds the whole book.
    private const long Restarted = 1;

    // As the stream of candles lays its topics out; each request has a subscription of its own, which tells of its connection.
    private const int BatchSize = 10;

    public async Task<IBybitOrderBookSubscription> SubscribeAsync(
        int depth,
        IReadOnlyCollection<string> symbols,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored,
        CancellationToken cancellationToken)
    {
        var subscription = new Subscription(this, depth, updated, lost, restored);

        try
        {
            foreach (string[] batch in symbols.Chunk(BatchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();
                subscription.Add(batch, await SubscribeAsync(depth, batch, updated, lost, restored));
            }
        }
        catch
        {
            await subscription.DisposeAsync();

            throw;
        }

        return subscription;
    }

    private async Task<UpdateSubscription> SubscribeAsync(
        int depth,
        string[] batch,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored)
    {
        // Made with no token: CryptoExchange.Net closes a subscription when the token it was made with is cancelled.
        WebSocketResult<UpdateSubscription> result = await bybit.V5LinearApi.SubscribeToOrderbookUpdatesAsync(
            batch,
            depth,
            update => Tell(update, updated),
            CancellationToken.None);

        if (!result.Success)
        {
            throw new TransientExchangeException($"Bybit did not take a subscription to its order books: {result.Error?.Message}");
        }

        result.Data.ConnectionLost += () =>
        {
            logger.LogWarning("A connection of the order books of Bybit is lost: {Count} symbols are not heard, {First} the first.", batch.Length, batch[0]);
            Tell(batch, lost);
        };
        result.Data.ConnectionRestored += after =>
        {
            logger.LogInformation(
                "A connection of the order books of Bybit is back after {Lost}: {Count} symbols are heard again, {First} the first.",
                after,
                batch.Length,
                batch[0]);
            Tell(batch, restored);
        };

        return result.Data;
    }

    private void Tell(DataEvent<BybitOrderbook> update, Action<BybitOrderBookUpdate> updated)
    {
        try
        {
            DateTime sent = update.DataTime ?? update.Data.Timestamp;
            updated(
                new BybitOrderBookUpdate(
                    update.Data.Symbol,
                    update.UpdateType == SocketUpdateType.Snapshot || update.Data.UpdateId == Restarted,
                    new DateTimeOffset(DateTime.SpecifyKind(sent, DateTimeKind.Utc)),
                    Levels(update.Data.Bids),
                    Levels(update.Data.Asks)));
        }
        catch (Exception exception)
        {
            // A listener that failed: this message is dropped, the stream goes on.
            logger.LogError(exception, "A message of the order book of {Symbol} of the stream of Bybit is dropped.", update.Data.Symbol);
        }
    }

    private void Tell(string[] symbols, Action<IReadOnlyCollection<string>> listener)
    {
        try
        {
            listener(symbols);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "A listener of the connections of the order books of Bybit failed.");
        }
    }

    private static OrderBookLevel[] Levels(BybitOrderbookEntry[] entries)
    {
        var levels = new OrderBookLevel[entries.Length];

        for (var index = 0; index < entries.Length; index++)
        {
            levels[index] = new OrderBookLevel(entries[index].Price, entries[index].Quantity);
        }

        return levels;
    }

    private sealed class Subscription(
        BybitOrderBookStreamClient client,
        int depth,
        Action<BybitOrderBookUpdate> updated,
        Action<IReadOnlyCollection<string>> lost,
        Action<IReadOnlyCollection<string>> restored) : IBybitOrderBookSubscription
    {
        private readonly Lock _lock = new Lock();

        // The symbols of each request and its subscription.
        private readonly List<(string[] Symbols, UpdateSubscription Subscription)> _batches = [];

        public IReadOnlyCollection<string> Symbols
        {
            get
            {
                lock (_lock)
                {
                    return [.. _batches.SelectMany(batch => batch.Symbols)];
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            UpdateSubscription[] subscriptions;

            lock (_lock)
            {
                subscriptions = [.. _batches.Select(batch => batch.Subscription)];
                _batches.Clear();
            }

            await Task.WhenAll(subscriptions.Select(subscription => subscription.CloseAsync()));
        }

        public async Task ResubscribeAsync(string symbol, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string[] Symbols, UpdateSubscription Subscription) batch;

            lock (_lock)
            {
                int index = _batches.FindIndex(batch => batch.Symbols.Contains(symbol));

                if (index < 0)
                {
                    return;
                }

                batch = _batches[index];
                _batches.RemoveAt(index);
            }

            await batch.Subscription.CloseAsync();
            client.Tell(batch.Symbols, lost);
            Add(batch.Symbols, await client.SubscribeAsync(depth, batch.Symbols, updated, lost, restored));
        }

        public void Add(string[] symbols, UpdateSubscription subscription)
        {
            lock (_lock)
            {
                _batches.Add((symbols, subscription));
            }
        }
    }
}