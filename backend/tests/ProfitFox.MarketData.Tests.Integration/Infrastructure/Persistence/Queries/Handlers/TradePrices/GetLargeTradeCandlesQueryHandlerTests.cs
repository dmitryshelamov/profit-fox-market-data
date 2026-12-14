using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

using static ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices.TradePriceReadFixture;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

[TestFixture]
public class GetLargeTradeCandlesQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        _reads = await TradePriceReadFixture.CreateAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _reads.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = Midnight.AddHours(14);

    private TradePriceReadFixture _reads = null!;

    [Test]
    public async Task A_candle_sums_the_buys_and_the_sells_of_its_large_orders_and_a_candle_without_any_is_not_told()
    {
        await _reads.LargeAsync(
            Large(Hour.AddMinutes(1), TradeSide.Buy, turnover: 500_000m),
            Large(Hour.AddMinutes(2), TradeSide.Buy, turnover: 700_000m),
            Large(Hour.AddMinutes(3), TradeSide.Sell, turnover: 790_000m),
            Large(Hour.AddMinutes(4), TradeSide.Sell, turnover: 20_000m),
            Large(Hour.AddHours(-2), TradeSide.Sell, turnover: 30_000m));

        LargeTradeCandlesInternal candles = await _reads.ReadAsync(
            new GetLargeTradeCandlesQuery(Sol.Id, new LargeTradeCandleWindow(CandleInterval.OneHour, minTurnover: 25_000m, before: null, limit: null)));

        Assert.That(
            candles.Candles,
            Is.EqualTo(
                new[]
                {
                    new LargeTradeCandleInternal(Hour, BuyTurnover: 1_200_000m, SellTurnover: 790_000m, BuyCount: 2, SellCount: 1),
                    new LargeTradeCandleInternal(Hour.AddHours(-2), BuyTurnover: 0m, SellTurnover: 30_000m, BuyCount: 0, SellCount: 1)
                }));
    }

    [Test]
    public void A_turnover_below_the_one_storage_keeps_is_refused()
    {
        Assert.ThrowsAsync<QueryRefusedException>(() => _reads.ReadAsync(
            new GetLargeTradeCandlesQuery(Sol.Id, new LargeTradeCandleWindow(CandleInterval.OneHour, minTurnover: 5_000m, before: null, limit: null))));
    }

    [Test]
    public async Task Candles_before_a_time_are_at_most_the_limit_back_from_it()
    {
        await _reads.LargeAsync(
            Large(Hour.AddMinutes(1), TradeSide.Buy, turnover: 30_000m),
            Large(Hour.AddHours(-1), TradeSide.Buy, turnover: 40_000m),
            Large(Hour.AddHours(-3), TradeSide.Buy, turnover: 50_000m));

        LargeTradeCandlesInternal candles = await _reads.ReadAsync(
            new GetLargeTradeCandlesQuery(Sol.Id, new LargeTradeCandleWindow(CandleInterval.OneHour, minTurnover: 25_000m, before: Hour, limit: 2)));

        Assert.That(candles.Candles.Select(candle => candle.Time), Is.EqualTo(new[] { Hour.AddHours(-1) }));
    }
}