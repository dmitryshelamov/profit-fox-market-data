using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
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
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync([Linear, Spot, Share], CancellationToken.None);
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

    private static string WallsUrl(Guid instrumentId, DateTimeOffset from, DateTimeOffset to, string? more = null)
    {
        string url = $"api/instruments/{instrumentId}/order-book/walls?from={from.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}&to={to.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}";

        return more is null ? url : $"{url}&{more}";
    }

    private Task SaveWallsAsync(params Wall[] walls)
    {
        return _walls.SaveAsync(walls, Hour.AddHours(5), CancellationToken.None);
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