using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace ProfitFox.MarketData.Tests.Integration.Sockets;

[TestFixture]
public class FakeBybitSocketServerTests
{
    [SetUp]
    public async Task SetUp()
    {
        _server = await FakeBybitSocketServer.StartAsync();
        _socket = new ClientWebSocket();
        await _socket.ConnectAsync(new Uri(_server.Address + Linear), CancellationToken.None);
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
    private ClientWebSocket _socket = null!;

    private async Task SendAsync(string message)
    {
        await _socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
    }

    private async Task<JsonObject> ReceiveAsync()
    {
        var buffer = new byte[64 * 1024];
        using var patience = new CancellationTokenSource(Patience);
        WebSocketReceiveResult received = await _socket.ReceiveAsync(buffer, patience.Token);

        return JsonNode.Parse(Encoding.UTF8.GetString(buffer, index: 0, received.Count))!.AsObject();
    }

    [Test]
    public async Task A_snapshot_and_a_change_of_a_book_reach_a_subscriber_as_Bybit_sends_them()
    {
        await SendAsync("""{"op":"subscribe","req_id":"1","args":["orderbook.1000.BTCUSDT"]}""");
        await ReceiveAsync();

        await _server.PushMessageAsync(
            Linear,
            FakeBybitSocketServer.OrderBook(depth: 1000, "BTCUSDT", snapshot: true, Time, [(99.9m, 10m)], [(100.1m, 4m)], updateId: 1, sequence: 70));
        await _server.PushMessageAsync(
            Linear,
            FakeBybitSocketServer.OrderBook(depth: 1000, "BTCUSDT", snapshot: false, Time.AddMilliseconds(200), [(99.8m, 7m)], [(100.1m, 0m)], updateId: 2, sequence: 71));
        JsonObject snapshot = await ReceiveAsync();
        JsonObject change = await ReceiveAsync();

        Assert.Multiple(() =>
        {
            Assert.That(snapshot["topic"]!.GetValue<string>(), Is.EqualTo("orderbook.1000.BTCUSDT"));
            Assert.That(snapshot["type"]!.GetValue<string>(), Is.EqualTo("snapshot"));
            Assert.That(snapshot["ts"]!.GetValue<long>(), Is.EqualTo(Time.ToUnixTimeMilliseconds()));
            Assert.That(snapshot["cts"]!.GetValue<long>(), Is.LessThanOrEqualTo(Time.ToUnixTimeMilliseconds()));
            Assert.That(snapshot["data"]!["s"]!.GetValue<string>(), Is.EqualTo("BTCUSDT"));
            Assert.That(snapshot["data"]!["b"]!.ToJsonString(), Is.EqualTo("""[["99.9","10"]]"""));
            Assert.That(snapshot["data"]!["a"]!.ToJsonString(), Is.EqualTo("""[["100.1","4"]]"""));
            Assert.That(snapshot["data"]!["u"]!.GetValue<long>(), Is.EqualTo(1));
            Assert.That(snapshot["data"]!["seq"]!.GetValue<long>(), Is.EqualTo(70));
            Assert.That(change["type"]!.GetValue<string>(), Is.EqualTo("delta"));
            Assert.That(change["ts"]!.GetValue<long>(), Is.EqualTo(Time.AddMilliseconds(200).ToUnixTimeMilliseconds()));
            Assert.That(change["data"]!["b"]!.ToJsonString(), Is.EqualTo("""[["99.8","7"]]"""));
            Assert.That(change["data"]!["a"]!.ToJsonString(), Is.EqualTo("""[["100.1","0"]]"""));
            Assert.That(change["data"]!["u"]!.GetValue<long>(), Is.EqualTo(2));
            Assert.That(change["data"]!["seq"]!.GetValue<long>(), Is.EqualTo(71));
        });
    }
}