using NSubstitute;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

using static ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices.TradePriceReadFixture;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

[TestFixture]
public class GetLargeTradeSumsQueryHandlerTests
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

    private TradePriceReadFixture _reads = null!;

    [Test]
    public void A_turnover_below_the_one_storage_keeps_is_refused()
    {
        Assert.ThrowsAsync<QueryRefusedException>(() => _reads.ReadAsync(new GetLargeTradeSumsQuery(Sol.Id, MinTurnover: 5_000m)));
    }

    [Test]
    public async Task The_four_windows_sum_the_orders_up_to_now_the_ones_not_stored_yet_among_them()
    {
        await _reads.LargeAsync(
            Large(Now.AddSeconds(-35), TradeSide.Buy, turnover: 300_000m),
            Large(Now.AddSeconds(-55), TradeSide.Sell, turnover: 240_000m),
            Large(Now.AddSeconds(-50), TradeSide.Sell, turnover: 20_000m),
            Large(Now.AddMinutes(-4), TradeSide.Buy, turnover: 100_000m),
            Large(Now.AddMinutes(-30), TradeSide.Sell, turnover: 50_000m),
            Large(Now.AddHours(-20), TradeSide.Buy, turnover: 70_000m),
            Large(Now.AddHours(-25), TradeSide.Buy, turnover: 900_000m));
        _reads.Live.UnsavedLargeTrades(Sol.Id, 25_000m).Returns([Large(Now.AddSeconds(-1), TradeSide.Buy, turnover: 120_000m)]);

        LargeTradeSumsInternal sums = await _reads.ReadAsync(new GetLargeTradeSumsQuery(Sol.Id, MinTurnover: 25_000m));

        Assert.That(
            sums.Windows,
            Is.EqualTo(
                new[]
                {
                    new LargeTradeSumInternal(Seconds: 60, BuyTurnover: 420_000m, SellTurnover: 240_000m, BuyCount: 2, SellCount: 1),
                    new LargeTradeSumInternal(Seconds: 300, BuyTurnover: 520_000m, SellTurnover: 240_000m, BuyCount: 3, SellCount: 1),
                    new LargeTradeSumInternal(Seconds: 3600, BuyTurnover: 520_000m, SellTurnover: 290_000m, BuyCount: 3, SellCount: 2),
                    new LargeTradeSumInternal(Seconds: 86400, BuyTurnover: 590_000m, SellTurnover: 290_000m, BuyCount: 4, SellCount: 2)
                }));
    }
}