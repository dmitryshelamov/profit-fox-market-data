using System.Threading.Channels;

using Bybit.Net;
using Bybit.Net.Clients;
using Bybit.Net.Objects.Options;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;
using ProfitFox.MarketData.Tests.Integration.Sockets;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Exchanges.Bybit;

[TestFixture]
public class BybitOrderBookStreamClientTests
{
    [SetUp]
    public async Task SetUp()
    {
        _server = await FakeBybitSocketServer.StartAsync();
        _socket = new BybitSocketClient(
            Options.Create(
                new BybitSocketOptions
                {
                    Environment = BybitEnvironment.CreateCustom("fake", BybitEnvironment.Live.RestBaseAddress, _server.Address),
                    SocketIndividualSubscriptionCombineTarget = 100,

                    // A test of a broken connection does not wait the five seconds the client waits by default.
                    ReconnectInterval = TimeSpan.FromMilliseconds(100)
                }),
            NullLoggerFactory.Instance);
        _stream = new BybitOrderBookStreamClient(_socket, NullLogger<BybitOrderBookStreamClient>.Instance);
        _updated = Channel.CreateUnbounded<BybitOrderBookUpdate>();
        _lost = Channel.CreateUnbounded<IReadOnlyCollection<string>>();
        _restored = Channel.CreateUnbounded<IReadOnlyCollection<string>>();
    }

    [TearDown]
    public async Task TearDown()
    {
        _socket.Dispose();
        await _server.DisposeAsync();
    }

    private const string Linear = "/v5/public/linear";

    private static readonly DateTimeOffset Time = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 9, minute: 0, second: 7, TimeSpan.Zero);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private FakeBybitSocketServer _server = null!;
    private BybitSocketClient _socket = null!;
    private BybitOrderBookStreamClient _stream = null!;
    private Channel<BybitOrderBookUpdate> _updated = null!;
    private Channel<IReadOnlyCollection<string>> _lost = null!;
    private Channel<IReadOnlyCollection<string>> _restored = null!;

    private Task<IBybitOrderBookSubscription> SubscribeAsync(int depth, params string[] symbols)
    {
        return _stream.SubscribeAsync(
            depth,
            symbols,
            update => _updated.Writer.TryWrite(update),
            lost => _lost.Writer.TryWrite(lost),
            restored => _restored.Writer.TryWrite(restored),
            CancellationToken.None);
    }

    private async Task<BybitOrderBookUpdate> NextUpdateAsync()
    {
        return await _updated.Reader.ReadAsync().AsTask().WaitAsync(Patience);
    }

    private static string[] Symbols(int count)
    {
        return [.. Enumerable.Range(start: 1, count).Select(number => $"C{number}USDT")];
    }

    [Test]
    public async Task A_broken_connection_is_told_as_lost_and_as_restored_once_its_symbols_are_subscribed_to_again()
    {
        await SubscribeAsync(depth: 1000, "BTCUSDT", "ETHUSDT");

        _server.BreakConnections();

        IReadOnlyCollection<string> lost = await _lost.Reader.ReadAsync().AsTask().WaitAsync(Patience);
        IReadOnlyCollection<string> restored = await _restored.Reader.ReadAsync().AsTask().WaitAsync(Patience);
        Assert.Multiple(() =>
        {
            Assert.That(lost, Is.EqualTo(new[] { "BTCUSDT", "ETHUSDT" }));
            Assert.That(restored, Is.EqualTo(new[] { "BTCUSDT", "ETHUSDT" }));
            Assert.That(_server.Topics(Linear), Is.EquivalentTo(new[] { "orderbook.1000.BTCUSDT", "orderbook.1000.ETHUSDT" }));
        });
    }

    [Test]
    public async Task A_disposed_subscription_unsubscribes()
    {
        IBybitOrderBookSubscription subscription = await SubscribeAsync(depth: 1000, "BTCUSDT");

        await subscription.DisposeAsync();

        Assert.DoesNotThrowAsync(_server.WaitForNoTopicsAsync);
    }

    [Test]
    public async Task A_resubscribed_symbol_is_unsubscribed_and_subscribed_to_again_with_its_request_whose_symbols_are_told_lost_first()
    {
        string[] symbols = Symbols(12);
        IBybitOrderBookSubscription subscription = await SubscribeAsync(depth: 1000, symbols);
        _server.SubscribeRequests.Clear();

        await subscription.ResubscribeAsync("C11USDT", CancellationToken.None);

        IReadOnlyCollection<string> lost = await _lost.Reader.ReadAsync().AsTask().WaitAsync(Patience);
        Assert.Multiple(() =>
        {
            Assert.That(lost, Is.EqualTo(new[] { "C11USDT", "C12USDT" }));
            Assert.That(_server.SubscribeRequests, Is.EqualTo(new[] { new[] { "orderbook.1000.C11USDT", "orderbook.1000.C12USDT" } }));
            Assert.That(_server.Topics(Linear), Is.EquivalentTo(symbols.Select(symbol => $"orderbook.1000.{symbol}")));
            Assert.That(subscription.Symbols, Is.EquivalentTo(symbols));
        });
    }

    [Test]
    public async Task A_resubscription_Bybit_refuses_fails_and_leaves_the_symbols_of_its_request_unsubscribed()
    {
        string[] symbols = Symbols(12);
        IBybitOrderBookSubscription subscription = await SubscribeAsync(depth: 1000, symbols);
        _server.RefusedTopics["orderbook.1000.C12USDT"] = true;

        Assert.ThrowsAsync<TransientExchangeException>(() => subscription.ResubscribeAsync("C11USDT", CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(subscription.Symbols, Is.EquivalentTo(symbols.Take(10)));
            Assert.That(_server.Topics(Linear), Is.EquivalentTo(symbols.Take(10).Select(symbol => $"orderbook.1000.{symbol}")));
        });
    }

    [Test]
    public async Task A_snapshot_and_a_change_are_told_with_their_levels_and_the_time_Bybit_sent_them()
    {
        await SubscribeAsync(depth: 1000, "BTCUSDT");

        await _server.PushMessageAsync(
            Linear,
            FakeBybitSocketServer.OrderBook(depth: 1000, "BTCUSDT", snapshot: true, Time, [(99.9m, 10m), (99.8m, 5m)], [(100.1m, 4m)]));
        await _server.PushMessageAsync(
            Linear,
            FakeBybitSocketServer.OrderBook(depth: 1000, "BTCUSDT", snapshot: false, Time.AddMilliseconds(200), [(99.8m, 0m)], [], updateId: 2, sequence: 2));
        BybitOrderBookUpdate snapshot = await NextUpdateAsync();
        BybitOrderBookUpdate change = await NextUpdateAsync();

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.Symbol, Is.EqualTo("BTCUSDT"));
            Assert.That(snapshot.IsSnapshot, Is.True);
            Assert.That(snapshot.Time, Is.EqualTo(Time));
            Assert.That(snapshot.Bids, Is.EqualTo(new[] { new OrderBookLevel(price: 99.9m, size: 10m), new OrderBookLevel(price: 99.8m, size: 5m) }));
            Assert.That(snapshot.Asks, Is.EqualTo(new[] { new OrderBookLevel(price: 100.1m, size: 4m) }));
            Assert.That(change.IsSnapshot, Is.False);
            Assert.That(change.Time, Is.EqualTo(Time.AddMilliseconds(200)));
            Assert.That(change.Bids, Is.EqualTo(new[] { new OrderBookLevel(price: 99.8m, size: 0m) }));
            Assert.That(change.Asks, Is.Empty);
        });
    }

    // Bybit sends a change with the update id 1 after its own service restarted: it holds the whole book.
    [Test]
    public async Task A_change_with_the_update_id_1_is_told_as_a_snapshot()
    {
        await SubscribeAsync(depth: 1000, "BTCUSDT");

        await _server.PushMessageAsync(
            Linear,
            FakeBybitSocketServer.OrderBook(depth: 1000, "BTCUSDT", snapshot: false, Time, [(99.9m, 10m)], [(100.1m, 4m)], updateId: 1, sequence: 900));

        BybitOrderBookUpdate update = await NextUpdateAsync();
        Assert.That(update.IsSnapshot, Is.True);
    }

    [Test]
    public async Task A_subscription_Bybit_refuses_fails_and_leaves_nothing_subscribed()
    {
        _server.RefusedTopics["orderbook.1000.C12USDT"] = true;

        Assert.ThrowsAsync<TransientExchangeException>(() => SubscribeAsync(depth: 1000, Symbols(12)));

        await _server.WaitForNoTopicsAsync();
    }

    [TestCase(200)]
    [TestCase(1000)]
    public async Task The_books_are_subscribed_to_at_the_depth_asked_for(int depth)
    {
        await SubscribeAsync(depth, "BTCUSDT");

        Assert.That(_server.SubscribeRequests, Is.EqualTo(new[] { new[] { $"orderbook.{depth}.BTCUSDT" } }));
    }

    [Test]
    public async Task The_symbols_are_subscribed_to_ten_a_request_on_the_linear_stream()
    {
        string[] symbols = Symbols(12);

        await SubscribeAsync(depth: 1000, symbols);

        Assert.Multiple(() =>
        {
            Assert.That(_server.SubscribeRequests.Select(topics => topics.Length), Is.EqualTo(new[] { 10, 2 }));
            Assert.That(_server.Topics(Linear), Is.EquivalentTo(symbols.Select(symbol => $"orderbook.1000.{symbol}")));
        });
    }
}