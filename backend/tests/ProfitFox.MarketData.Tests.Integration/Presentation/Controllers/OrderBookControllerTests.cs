using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Tests.Integration.Http;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Presentation.Controllers;

[TestFixture]
public class OrderBookControllerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _app.Bybit.Requests.Clear();
        _services = IntegrationEnvironment.Services();
        _minutes = _services.GetRequiredService<IOrderBookMinuteRepository>();
        _walls = _services.GetRequiredService<IOrderBookWallRepository>();
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync([Linear, Spot, SolSpot, Share, UsdcPerpetual, Futures, Delisted], CancellationToken.None);
        Books.Clear();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    private static readonly Instrument Linear = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    private static readonly Instrument Spot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot());

    private static readonly Instrument Share = InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate());

    // A book of a spot pair Bybit gave serves five seconds from memory, so each test of one has a pair of its own.
    private static readonly Instrument SolSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL"));

    private static readonly Instrument UsdcPerpetual = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateUsdcPerpetual());

    private static readonly Instrument Futures = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateFutures());

    private static readonly Instrument Delisted = Delist(InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("LUNA")));

    private static readonly DateTimeOffset Sampled = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 14, minute: 32, second: 5, TimeSpan.Zero);

    private MarketDataTestApplication _app = null!;
    private HttpClient _client = null!;
    private ServiceProvider _services = null!;
    private IOrderBookMinuteRepository _minutes = null!;
    private IOrderBookWallRepository _walls = null!;

    [OneTimeSetUp]
    public void StartApp()
    {
        _app = new MarketDataTestApplication();
        _client = _app.CreateClient();
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private static string MinutesUrl(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, string? interval = null)
    {
        string url = $"api/instruments/{instrumentId}/order-book/minutes?from={from.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}&to={to.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}";

        return interval is null ? url : $"{url}&interval={interval}";
    }

    private LiveOrderBooks Books => _app.Services.GetRequiredService<LiveOrderBooks>();

    private static Instrument Delist(Instrument instrument)
    {
        instrument.Delist(Hour.AddDays(-1));

        return instrument;
    }

    private static OrderBookSample Sample(IEnumerable<OrderBookLevel> bids, IEnumerable<OrderBookLevel> asks)
    {
        var book = OrderBook.Create(depth: 1000);
        book.Snapshot(bids, asks);

        return book.Sample(Sampled)!;
    }

    // Buy orders of 99.9 with 10, 99.5 with 4 and 98 with 20 and sell orders of 100.1 with 4: the mid is 100.
    private static OrderBookSample Calm()
    {
        return Sample(
            [new OrderBookLevel(price: 99.9m, size: 10m), new OrderBookLevel(price: 99.5m, size: 4m), new OrderBookLevel(price: 98m, size: 20m)],
            [new OrderBookLevel(price: 100.1m, size: 4m)]);
    }

    private async Task<JsonElement> NowAsync(Guid instrumentId)
    {
        return await _client.GetFromJsonAsync<JsonElement>($"api/instruments/{instrumentId}/order-book", Json);
    }

    private static void AssertNone(JsonElement book)
    {
        Assert.Multiple(() =>
        {
            foreach (string value in new[] { "time", "bid", "ask", "spread", "buySlippage", "sellSlippage", "bidReach", "askReach", "wallThreshold" })
            {
                Assert.That(book.GetProperty(value).ValueKind, Is.EqualTo(JsonValueKind.Null), value);
            }

            Assert.That(book.GetProperty("bands").GetArrayLength(), Is.Zero);
            Assert.That(book.GetProperty("walls").GetArrayLength(), Is.Zero);
        });
    }

    private static string MapUrl(Guid instrumentId, string interval, DateTimeOffset from, DateTimeOffset to)
    {
        return $"api/instruments/{instrumentId}/order-book/map?interval={interval}&from={from.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}&to={to.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}";
    }

    private static string WallsUrl(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, string? more = null)
    {
        string url = $"api/instruments/{instrumentId}/order-book/walls?from={from.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}&to={to.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}";

        return more is null ? url : $"{url}&{more}";
    }

    private Task SaveWallsAsync(params Wall[] walls)
    {
        return _walls.SaveAsync(walls, Hour.AddHours(5), CancellationToken.None);
    }

    [TestCase("map?from=2026-12-11T10:00:00Z&to=2026-12-11T11:00:00Z")]
    [TestCase("map?interval=2h&from=2026-12-11T10:00:00Z&to=2026-12-11T12:00:00Z")]
    public async Task A_read_of_the_map_without_an_interval_of_the_list_is_a_bad_request_that_names_them(string read)
    {
        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Linear.Id}/order-book/{read}");

        Assert.Multiple(async () =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("5m, 15m, 1h, 4h, 1d"));
        });
    }

    [TestCase("map?interval=1h&from=2026-12-11T11:00:00Z&to=2026-12-11T10:00:00Z")]
    [TestCase("map?interval=1h&from=2026-12-11T10:30:00Z&to=2026-12-11T12:00:00Z")]
    [TestCase("map?interval=5m&from=2026-12-11T10:00:00Z")]
    public async Task A_window_of_the_map_the_API_cannot_give_is_a_bad_request(string read)
    {
        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Linear.Id}/order-book/{read}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("minTurnover=-1")]
    [TestCase("minSeconds=-1")]
    [TestCase("cursor=not-a-cursor")]
    public async Task A_read_of_walls_with_a_least_value_below_zero_or_a_cursor_that_is_none_is_a_bad_request(string more)
    {
        HttpResponseMessage response = await _client.GetAsync(WallsUrl(Linear.Id, Hour, Hour.AddHours(1), more));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("2h")]
    [TestCase("1m")]
    [TestCase("")]
    public async Task An_interval_of_minutes_not_in_the_list_is_a_bad_request_that_names_the_ones_there_are(string interval)
    {
        HttpResponseMessage response = await _client.GetAsync(MinutesUrl(Linear.Id, Hour, Hour.AddHours(2), interval));

        Assert.Multiple(async () =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("5m, 15m, 1h, 4h, 1d"));
        });
    }

    [TestCase("walls?from=2026-12-11T11:00:00Z&to=2026-12-11T10:00:00Z")]
    [TestCase("walls?from=2026-12-11T10:00:00Z")]
    public async Task A_window_of_walls_the_API_cannot_give_is_a_bad_request(string read)
    {
        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Linear.Id}/order-book/{read}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("from=2026-12-11T11:00:00Z&to=2026-12-11T10:00:00Z")]
    [TestCase("from=2026-12-11T10:30:00Z&to=2026-12-11T12:00:00Z&interval=1h")]
    [TestCase("from=2026-12-11T10:00:00Z")]
    public async Task A_window_of_minutes_the_API_cannot_give_is_a_bad_request(string window)
    {
        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Linear.Id}/order-book/minutes?{window}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Minutes_by_the_hour_come_one_row_an_hour()
    {
        await _minutes.SaveAsync(
            [
                OrderBookMinuteGenerator.Generate(Linear.Id, Hour, samples: 60, spread: 0.001),
                OrderBookMinuteGenerator.Generate(Linear.Id, Hour.AddMinutes(1), samples: 30, spread: 0.004)
            ],
            CancellationToken.None);

        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(MinutesUrl(Linear.Id, Hour, Hour.AddHours(1), "1h"), Json);

        JsonElement hour = read.GetProperty("minutes").EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(hour.GetProperty("time").GetDateTimeOffset(), Is.EqualTo(Hour));
            Assert.That(hour.GetProperty("samples").GetInt32(), Is.EqualTo(90));
            Assert.That(hour.GetProperty("spread").GetDouble(), Is.EqualTo(0.002).Within(1e-12));
        });
    }

    [Test]
    public async Task Minutes_of_an_instrument_the_catalog_does_not_have_are_not_found()
    {
        HttpResponseMessage response = await _client.GetAsync(MinutesUrl(Guid.NewGuid(), Hour, Hour.AddHours(1)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Minutes_of_a_pair_whose_book_is_not_collected_are_an_empty_list()
    {
        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(MinutesUrl(Spot.Id, Hour, Hour.AddHours(1)), Json);

        Assert.Multiple(() =>
        {
            Assert.That(read.GetProperty("minutes").GetArrayLength(), Is.Zero);
            Assert.That(read.GetProperty("continueFrom").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task The_book_now_of_a_collected_contract_is_its_last_sample_and_asks_no_exchange()
    {
        Books.Publish(Linear.Id, new LiveOrderBook(Calm(), WallThreshold: null, []));

        JsonElement book = await NowAsync(Linear.Id);

        JsonElement[] bands = [.. book.GetProperty("bands").EnumerateArray()];
        Assert.Multiple(() =>
        {
            Assert.That(book.GetProperty("time").GetDateTimeOffset(), Is.EqualTo(Sampled));
            Assert.That(book.GetProperty("bid").GetDecimal(), Is.EqualTo(99.9m));
            Assert.That(book.GetProperty("ask").GetDecimal(), Is.EqualTo(100.1m));
            Assert.That(book.GetProperty("spread").GetDouble(), Is.EqualTo(0.002).Within(1e-12));
            Assert.That(book.GetProperty("bidReach").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(bands.Select(band => band.GetProperty("percent").GetDecimal()), Is.EqualTo(new[] { 0.25m, 0.5m, 1m, 2m, 5m }));
            Assert.That(bands.Select(band => band.GetProperty("bid").GetDouble()), Is.EqualTo(new double[] { 999, 1397, 1397, 3357, 3357 }));
            Assert.That(_app.Bybit.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task The_book_now_of_a_collected_contract_without_a_threshold_yet_has_its_values_and_no_walls()
    {
        Books.Publish(Linear.Id, new LiveOrderBook(Calm(), WallThreshold: null, []));

        JsonElement book = await NowAsync(Linear.Id);

        Assert.Multiple(() =>
        {
            Assert.That(book.GetProperty("spread").GetDouble(), Is.EqualTo(0.002).Within(1e-12));
            Assert.That(book.GetProperty("wallThreshold").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(book.GetProperty("walls").GetArrayLength(), Is.Zero);
        });
    }

    [Test]
    public async Task The_book_now_of_a_contract_not_collected_has_no_time_no_values_and_no_walls()
    {
        AssertNone(await NowAsync(Linear.Id));
    }

    [Test]
    public async Task The_book_now_of_a_dense_contract_reaches_about_0_0021_with_no_depth_in_the_bands()
    {
        // 1000 buy orders from 99.99 to 99.79 and 1000 sell orders from 100.01 to 100.21 around the mid of 100.
        OrderBookSample sample = Sample(
            Enumerable.Range(start: 0, count: 1000).Select(level => new OrderBookLevel(99.99m - level * 0.0002m, size: 1m)),
            Enumerable.Range(start: 0, count: 1000).Select(level => new OrderBookLevel(100.01m + level * 0.0002m, size: 1m)));
        Books.Publish(Linear.Id, new LiveOrderBook(sample, WallThreshold: null, []));

        JsonElement book = await NowAsync(Linear.Id);

        Assert.Multiple(() =>
        {
            Assert.That(book.GetProperty("bidReach").GetDouble(), Is.EqualTo(0.0021).Within(0.0001));
            Assert.That(book.GetProperty("askReach").GetDouble(), Is.EqualTo(0.0021).Within(0.0001));
            Assert.That(book.GetProperty("bands").EnumerateArray().Select(band => band.GetProperty("bid").ValueKind), Is.All.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task The_book_now_of_an_instrument_the_catalog_does_not_have_is_not_found()
    {
        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Guid.NewGuid()}/order-book");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task The_book_now_of_an_instrument_without_one_has_no_time_and_asks_no_exchange()
    {
        foreach (Instrument instrument in new[] { Share, UsdcPerpetual, Futures, Delisted })
        {
            Books.Publish(instrument.Id, new LiveOrderBook(Calm(), WallThreshold: null, []));

            AssertNone(await NowAsync(instrument.Id));
        }

        Assert.That(_app.Bybit.Requests, Is.Empty);
    }

    [Test]
    public async Task The_book_now_of_a_spot_pair_Bybit_refuses_is_a_bad_gateway()
    {
        _app.Bybit.RespondJson(BybitAnswers.Error(code: 10001, "params error: symbol invalid"));

        HttpResponseMessage response = await _client.GetAsync($"api/instruments/{Spot.Id}/order-book");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
    }

    [Test]
    public async Task The_book_now_of_a_spot_pair_is_a_snapshot_of_Bybit_asked_for_once_for_two_reads_in_a_row()
    {
        _app.Bybit.RespondJson(BybitAnswers.OrderBook("SOLUSDT", Sampled, [["239.98", "120.5"], ["239.97", "40"]], [["240.02", "10"]]));

        JsonElement first = await NowAsync(SolSpot.Id);
        JsonElement second = await NowAsync(SolSpot.Id);

        Uri request = _app.Bybit.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.AbsolutePath, Is.EqualTo("/v5/market/orderbook"));
            Assert.That(request.Query, Does.Contain("category=spot").And.Contain("symbol=SOLUSDT").And.Contain("limit=1000"));
            Assert.That(first.GetProperty("time").GetDateTimeOffset(), Is.EqualTo(Sampled));
            Assert.That(first.GetProperty("bid").GetDecimal(), Is.EqualTo(239.98m));
            Assert.That(first.GetProperty("ask").GetDecimal(), Is.EqualTo(240.02m));
            Assert.That(first.GetProperty("spread").GetDouble(), Is.EqualTo(0.04 / 240).Within(1e-12));
            Assert.That(first.GetProperty("bands").GetArrayLength(), Is.EqualTo(5));
            Assert.That(first.GetProperty("wallThreshold").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(first.GetProperty("walls").GetArrayLength(), Is.Zero);
            Assert.That(second.ToString(), Is.EqualTo(first.ToString()));
        });
    }

    [Test]
    public async Task The_book_now_tells_the_threshold_and_the_walls_that_stand_from_the_farthest_ask_to_the_farthest_bid()
    {
        Wall[] walls =
        [
            WallGenerator.Generate(Linear.Id, Sampled.AddMinutes(-30), OrderBookSide.Ask, price: 240.00m),
            WallGenerator.Generate(Linear.Id, Sampled.AddMinutes(-10), OrderBookSide.Bid, price: 236.00m),
            WallGenerator.Generate(Linear.Id, Sampled.AddHours(-2), OrderBookSide.Ask, price: 246.50m)
        ];
        Books.Publish(Linear.Id, new LiveOrderBook(Calm(), WallThreshold: 800_000m, walls));

        JsonElement book = await NowAsync(Linear.Id);

        JsonElement[] told = [.. book.GetProperty("walls").EnumerateArray()];
        Assert.Multiple(() =>
        {
            Assert.That(book.GetProperty("wallThreshold").GetDecimal(), Is.EqualTo(800_000m));
            Assert.That(told.Select(wall => wall.GetProperty("price").GetDecimal()), Is.EqualTo(new[] { 246.50m, 240.00m, 236.00m }));
            Assert.That(told.Select(wall => wall.GetProperty("endedAt").ValueKind), Is.All.EqualTo(JsonValueKind.Null));
            Assert.That(told[2].GetProperty("side").GetString(), Is.EqualTo("bid"));
        });
    }

    [Test]
    public async Task The_columns_of_the_map_come_as_json_on_rows_of_a_step_of_the_price()
    {
        await _services.GetRequiredService<IOrderBookMapRepository>().SaveAsync(
            [OrderBookMapColumnGenerator.Generate(Linear.Id, Hour, bidFrom: 5470, bids: [120_000.4, 0, 80_000], askFrom: 5480, asks: [2000])],
            CancellationToken.None);

        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(MapUrl(Linear.Id, "5m", Hour, Hour.AddHours(1)), Json);

        JsonElement column = read.GetProperty("columns").EnumerateArray().Single();
        Assert.Multiple(() =>
        {
            Assert.That(read.GetProperty("step").GetDecimal(), Is.EqualTo(0.001m));
            Assert.That(column.GetProperty("time").GetDateTimeOffset(), Is.EqualTo(Hour));
            Assert.That(column.GetProperty("samples").GetInt32(), Is.EqualTo(300));
            Assert.That(column.GetProperty("bidFrom").GetInt32(), Is.EqualTo(5470));
            Assert.That(column.GetProperty("bids").ToString(), Is.EqualTo("[120000,0,80000]"));
            Assert.That(column.GetProperty("askFrom").GetInt32(), Is.EqualTo(5480));
            Assert.That(column.GetProperty("asks").ToString(), Is.EqualTo("[2000]"));
            Assert.That(read.GetProperty("continueFrom").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task The_map_of_an_instrument_the_catalog_does_not_have_is_not_found()
    {
        HttpResponseMessage response = await _client.GetAsync(MapUrl(Guid.NewGuid(), "5m", Hour, Hour.AddHours(1)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task The_map_of_a_pair_whose_book_is_not_collected_is_an_empty_list()
    {
        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(MapUrl(Spot.Id, "1h", Hour, Hour.AddHours(1)), Json);

        Assert.That(read.GetProperty("columns").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task The_minutes_of_a_window_come_as_json_with_null_for_a_value_in_no_sample()
    {
        await _minutes.SaveAsync(
            [
                OrderBookMinuteGenerator.Generate(
                    Linear.Id,
                    Hour,
                    bidReach: 0.0021,
                    bidDepths: [100, 200, 300, null, null],
                    askDepths: [110, 210, 310, null, null])
            ],
            CancellationToken.None);

        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(MinutesUrl(Linear.Id, Hour, Hour.AddHours(1)), Json);

        JsonElement minute = read.GetProperty("minutes").EnumerateArray().Single();
        JsonElement[] bands = [.. minute.GetProperty("bands").EnumerateArray()];
        Assert.Multiple(() =>
        {
            Assert.That(minute.GetProperty("time").GetDateTimeOffset(), Is.EqualTo(Hour));
            Assert.That(minute.GetProperty("samples").GetInt32(), Is.EqualTo(60));
            Assert.That(minute.GetProperty("spread").GetDouble(), Is.EqualTo(0.001).Within(1e-12));
            Assert.That(minute.GetProperty("buySlippage").GetDouble(), Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(minute.GetProperty("sellSlippage").GetDouble(), Is.EqualTo(0.0002).Within(1e-12));
            Assert.That(minute.GetProperty("bidReach").GetDouble(), Is.EqualTo(0.0021).Within(1e-12));
            Assert.That(minute.GetProperty("askReach").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(bands.Select(band => band.GetProperty("percent").GetDecimal()), Is.EqualTo(new[] { 0.25m, 0.5m, 1m, 2m, 5m }));
            Assert.That(bands[0].GetProperty("bid").GetDouble(), Is.EqualTo(100));
            Assert.That(bands[3].GetProperty("bid").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(bands[4].GetProperty("ask").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(read.GetProperty("continueFrom").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task The_walls_of_a_window_come_as_json_from_the_latest_start_back_with_null_for_the_end_of_an_open_one()
    {
        await SaveWallsAsync(
            WallGenerator.Generate(Linear.Id, Hour.AddMinutes(30)),
            WallGenerator.Generate(
                Linear.Id,
                Hour.AddMinutes(-30),
                OrderBookSide.Bid,
                price: 236.00m,
                remaining: 0m,
                traded: 3300m,
                fills: 40,
                endedAt: Hour.AddMinutes(10),
                end: WallEnd.OutOfView));

        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(WallsUrl(Linear.Id, Hour, Hour.AddHours(1)), Json);

        JsonElement[] walls = [.. read.GetProperty("walls").EnumerateArray()];
        Assert.Multiple(() =>
        {
            Assert.That(walls, Has.Length.EqualTo(2));
            Assert.That(walls[0].GetProperty("side").GetString(), Is.EqualTo("ask"));
            Assert.That(walls[0].GetProperty("price").GetDecimal(), Is.EqualTo(240.00m));
            Assert.That(walls[0].GetProperty("startedAt").GetDateTimeOffset(), Is.EqualTo(Hour.AddMinutes(30)));
            Assert.That(walls[0].GetProperty("endedAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(walls[0].GetProperty("end").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(walls[0].GetProperty("placed").GetDecimal(), Is.EqualTo(3333m));
            Assert.That(walls[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(3033m));
            Assert.That(walls[0].GetProperty("filled").GetDecimal(), Is.EqualTo(300m));
            Assert.That(walls[0].GetProperty("cancelled").GetDecimal(), Is.EqualTo(0m));
            Assert.That(walls[0].GetProperty("fills").GetInt32(), Is.EqualTo(2));
            Assert.That(walls[1].GetProperty("side").GetString(), Is.EqualTo("bid"));
            Assert.That(walls[1].GetProperty("end").GetString(), Is.EqualTo("outOfView"));
            Assert.That(walls[1].GetProperty("endedAt").GetDateTimeOffset(), Is.EqualTo(Hour.AddMinutes(10)));
            Assert.That(read.GetProperty("next").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task Walls_of_a_window_from_the_first_day_of_the_calendar_come_as_any_others()
    {
        await SaveWallsAsync(WallGenerator.Generate(Linear.Id, Hour));

        JsonElement read = await _client.GetFromJsonAsync<JsonElement>(WallsUrl(Linear.Id, DateTimeOffset.MinValue, Hour.AddHours(1)), Json);

        Assert.That(read.GetProperty("walls").GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public async Task Walls_of_a_window_of_1500_come_in_two_answers_with_no_gap_and_no_repeat()
    {
        await SaveWallsAsync([.. Enumerable.Range(start: 0, count: 1500).Select(wall => WallGenerator.Generate(Linear.Id, Hour.AddSeconds(wall)))]);

        JsonElement first = await _client.GetFromJsonAsync<JsonElement>(WallsUrl(Linear.Id, Hour, Hour.AddHours(1)), Json);
        string cursor = Uri.EscapeDataString(first.GetProperty("next").GetString()!);
        JsonElement rest = await _client.GetFromJsonAsync<JsonElement>(WallsUrl(Linear.Id, Hour, Hour.AddHours(1), $"cursor={cursor}"), Json);

        DateTimeOffset[] starts =
        [
            .. first.GetProperty("walls").EnumerateArray().Concat(rest.GetProperty("walls").EnumerateArray())
                .Select(wall => wall.GetProperty("startedAt").GetDateTimeOffset())
        ];
        Assert.Multiple(() =>
        {
            Assert.That(first.GetProperty("walls").GetArrayLength(), Is.EqualTo(1000));
            Assert.That(rest.GetProperty("walls").GetArrayLength(), Is.EqualTo(500));
            Assert.That(rest.GetProperty("next").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(starts, Is.EqualTo(Enumerable.Range(start: 0, count: 1500).Reverse().Select(wall => Hour.AddSeconds(wall))));
        });
    }

    [Test]
    public async Task Walls_of_an_instrument_the_catalog_does_not_have_are_not_found()
    {
        HttpResponseMessage response = await _client.GetAsync(WallsUrl(Guid.NewGuid(), Hour, Hour.AddHours(1)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}