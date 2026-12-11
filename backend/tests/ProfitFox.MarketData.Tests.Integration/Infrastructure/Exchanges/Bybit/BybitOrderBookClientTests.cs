using Bybit.Net.Clients;
using Bybit.Net.Objects.Options;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;
using ProfitFox.MarketData.Infrastructure.Exchanges.Retry;
using ProfitFox.MarketData.Tests.Integration.Http;
using ProfitFox.MarketData.Tests.Integration.Settings;

using IMeterFactory = System.Diagnostics.Metrics.IMeterFactory;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Exchanges.Bybit;

[TestFixture]
public class BybitOrderBookClientTests
{
    [SetUp]
    public void SetUp()
    {
        _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        _requests = new MetricCollector<long>(_services.GetRequiredService<IMeterFactory>(), BybitRestMetricsHandler.MeterName, "profitfox.bybit.rest.requests");
        _bybit = new StubHttpHandler();
        _time = new FakeTimeProvider(Asked);

        // The rate limiter of the SDK is off: it would wait in real time.
        var gate = new BybitRequestGate(new FixedOptionsMonitor<BybitApiSettings>(new BybitApiSettings()), new ExchangeRetryExecutor(_time), _time);
        _books = new BybitOrderBookClient(
            new BybitRestClient(
                new HttpClient(new BybitRestMetricsHandler(_services.GetRequiredService<IMeterFactory>()) { InnerHandler = _bybit }),
                NullLoggerFactory.Instance,
                Options.Create(new BybitRestOptions { RateLimiterEnabled = false })),
            gate,
            _time);
    }

    [TearDown]
    public void TearDown()
    {
        _bybit.Dispose();
        _requests.Dispose();
        _services.Dispose();
    }

    private static readonly DateTimeOffset Asked = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 14, minute: 32, second: 5, TimeSpan.Zero);

    private ServiceProvider _services = null!;
    private MetricCollector<long> _requests = null!;
    private StubHttpHandler _bybit = null!;
    private FakeTimeProvider _time = null!;
    private BybitOrderBookClient _books = null!;

    private void BybitHas(DateTimeOffset time)
    {
        _bybit.RespondJson(BybitAnswers.OrderBook("SOLUSDT", time, [["239.98", "120.5"], ["239.97", "40"]], [["240.01", "10"]]));
    }

    [Test]
    public async Task A_book_asked_for_again_within_five_seconds_is_the_same_and_asks_Bybit_once()
    {
        BybitHas(Asked.AddMilliseconds(-40));
        BybitOrderBookSnapshot first = await _books.GetSpotAsync("SOLUSDT", CancellationToken.None);

        _time.Advance(TimeSpan.FromSeconds(3));
        BybitOrderBookSnapshot again = await _books.GetSpotAsync("SOLUSDT", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.SameAs(first));
            Assert.That(_bybit.Requests, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task A_book_asked_for_again_ten_seconds_later_asks_Bybit_again()
    {
        BybitHas(Asked.AddMilliseconds(-40));
        BybitHas(Asked.AddSeconds(10));
        await _books.GetSpotAsync("SOLUSDT", CancellationToken.None);

        _time.Advance(TimeSpan.FromSeconds(10));
        BybitOrderBookSnapshot again = await _books.GetSpotAsync("SOLUSDT", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(again.Time, Is.EqualTo(Asked.AddSeconds(10)));
            Assert.That(_bybit.Requests, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void A_book_Bybit_refuses_is_a_failure()
    {
        _bybit.RespondJson(BybitAnswers.Error(code: 10001, "params error: symbol invalid"));

        Assert.ThrowsAsync<HttpRequestException>(() => _books.GetSpotAsync("SOLUSDT", CancellationToken.None));
    }

    [Test]
    public async Task The_book_of_a_spot_pair_is_asked_for_a_thousand_levels_a_side_and_counted_among_the_requests_to_Bybit()
    {
        BybitHas(Asked.AddMilliseconds(-40));

        BybitOrderBookSnapshot book = await _books.GetSpotAsync("SOLUSDT", CancellationToken.None);

        Uri request = _bybit.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.AbsolutePath, Is.EqualTo("/v5/market/orderbook"));
            Assert.That(request.Query, Does.Contain("category=spot").And.Contain("symbol=SOLUSDT").And.Contain("limit=1000"));
            Assert.That(book.Time, Is.EqualTo(Asked.AddMilliseconds(-40)));
            Assert.That(book.Bids, Is.EqualTo(new[] { new OrderBookLevel(price: 239.98m, size: 120.5m), new OrderBookLevel(price: 239.97m, size: 40m) }));
            Assert.That(book.Asks, Is.EqualTo(new[] { new OrderBookLevel(price: 240.01m, size: 10m) }));
            Assert.That(_requests.GetMeasurementSnapshot().Single().Tags["bybit.endpoint"], Is.EqualTo("/v5/market/orderbook"));
        });
    }
}