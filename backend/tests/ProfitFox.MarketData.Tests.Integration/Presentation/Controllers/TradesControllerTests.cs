using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Presentation.Controllers;

[TestFixture]
public class TradesControllerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        await _services.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Share], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument Share = InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate());

    private MarketDataTestApplication _app = null!;
    private HttpClient _client = null!;
    private ServiceProvider _services = null!;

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

    // The five reads of an instrument, each with valid parameters.
    private static string[] Reads(Guid instrumentId)
    {
        string trades = $"api/instruments/{instrumentId}/trades";

        return
        [
            $"{trades}/footprint?interval=1h&step=0.05",
            $"{trades}/profile?from=2026-12-13T00:00:00Z&to=2026-12-14T00:00:00Z&step=0.25",
            $"{trades}/large?minTurnover=25000",
            $"{trades}/large/candles?interval=1h&minTurnover=25000",
            $"{trades}/large/sums?minTurnover=25000"
        ];
    }

    private async Task<HttpStatusCode> StatusAsync(string url)
    {
        using HttpResponseMessage response = await _client.GetAsync(url);

        return response.StatusCode;
    }

    [TestCase("footprint?interval=1m&step=0.05")]
    [TestCase("footprint?step=0.05")]
    [TestCase("footprint?interval=1h&step=0")]
    [TestCase("footprint?interval=1h&limit=301")]
    [TestCase("footprint?interval=1h&step=0.0000000000000000000000000001")]
    [TestCase("profile?from=2026-12-13T00:00:00Z&to=2026-12-14T00:00:00Z&step=0.0000000000000000000000000001")]
    [TestCase("profile?from=2026-08-15T00:00:00Z&to=2026-12-13T00:00:00Z&step=0.25")]
    [TestCase("profile?from=2026-12-13T00:00:00Z&to=2026-12-13T00:00:00Z&step=0.25")]
    [TestCase("large?minTurnover=5000")]
    [TestCase("large?minTurnover=25000&before=not-a-cursor")]
    [TestCase("large?minTurnover=25000&top=500")]
    [TestCase("large/candles?interval=1h&minTurnover=5000")]
    [TestCase("large/sums?minTurnover=5000")]
    public async Task A_read_with_a_value_out_of_its_rules_answers_400(string read)
    {
        Assert.That(await StatusAsync($"api/instruments/{Sol.Id}/trades/{read}"), Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task A_footprint_step_that_would_give_a_candle_more_than_2000_rows_answers_400()
    {
        await _services.GetRequiredService<ITradePriceMinuteRepository>()
            .SaveAsync(
                [
                    new TradePriceMinute(
                        Sol.Id,
                        Hour,
                        [
                            .. Enumerable.Range(start: 0, count: 3001)
                                .Select(cent => new TradePriceRow(50m + cent * 0.01m, buyVolume: 1m, sellVolume: 0m, buyCount: 1, sellCount: 0))
                        ])
                ],
                CancellationToken.None);

        Assert.That(
            await StatusAsync($"api/instruments/{Sol.Id}/trades/footprint?interval=1d&step=0.001&before=2026-12-14T00:00:00Z"),
            Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Every_read_of_a_share_answers_200_with_nothing_in_it()
    {
        foreach (string read in Reads(Share.Id))
        {
            using HttpResponseMessage response = await _client.GetAsync(read);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), read);
                Assert.That(
                    body.RootElement.EnumerateObject()
                        .Where(property => property.Value.ValueKind == JsonValueKind.Array)
                        .SelectMany(property => property.Value.EnumerateArray())
                        .Where(element => element.TryGetProperty("buyCount", out JsonElement count) && count.GetInt32() > 0),
                    Is.Empty,
                    read);
            });
        }
    }

    [Test]
    public async Task Every_read_of_an_instrument_the_catalog_does_not_have_answers_404()
    {
        foreach (string read in Reads(Guid.NewGuid()))
        {
            Assert.That(await StatusAsync(read), Is.EqualTo(HttpStatusCode.NotFound), read);
        }
    }

    [Test]
    public async Task The_footprint_answers_its_candles_with_their_rows_in_JSON()
    {
        await _services.GetRequiredService<ITradePriceMinuteRepository>()
            .SaveAsync(
                [new TradePriceMinute(Sol.Id, Hour.AddMinutes(5), [new TradePriceRow(price: 58.12m, buyVolume: 2m, sellVolume: 1.5m, buyCount: 1, sellCount: 1)])],
                CancellationToken.None);

        string json = await _client.GetStringAsync($"api/instruments/{Sol.Id}/trades/footprint?interval=15m&step=0.05&before=2026-12-13T14:15:00Z");

        Assert.That(
            JsonDocument.Parse(json).RootElement.ToString(),
            Is.EqualTo(
                """{"candles":[{"time":"2026-12-13T14:00:00+00:00","covered":false,"buyVolume":2,"sellVolume":1.5,"buyCount":1,"sellCount":1,"rows":[{"price":58.10,"buyVolume":2,"sellVolume":1.5,"buyCount":1,"sellCount":1}]}]}"""));
    }

    [Test]
    public async Task The_large_orders_answer_their_side_by_name_and_the_cursor_of_the_next_page()
    {
        await _services.GetRequiredService<ILargeTradeRepository>()
            .SaveAsync(
                [
                    new LargeTrade(Sol.Id, Hour.AddMilliseconds(312), TradeSide.Buy, price: 58.11m, volume: 2812m, turnover: 163_400m, fills: 9),
                    new LargeTrade(Sol.Id, Hour, TradeSide.Sell, price: 50m, volume: 600m, turnover: 30_000m, fills: 1)
                ],
                CancellationToken.None);

        JsonElement page = await _client.GetFromJsonAsync<JsonElement>($"api/instruments/{Sol.Id}/trades/large?minTurnover=25000&limit=1");

        Assert.Multiple(() =>
        {
            Assert.That(
                page.GetProperty("items")[0].ToString(),
                Is.EqualTo("""{"time":"2026-12-13T14:00:00.312+00:00","side":"Buy","price":58.11,"volume":2812,"turnover":163400,"fills":9}"""));
            Assert.That(page.GetProperty("next").GetString(), Is.Not.Null);
        });
    }
}