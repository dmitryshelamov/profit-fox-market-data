using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.OrderBooks;

[TestFixture]
public class OrderBookMapGridTests
{
    [Test]
    public void A_price_of_238_42_is_in_row_5476_from_238_2365_to_238_4747()
    {
        Assert.Multiple(() =>
        {
            Assert.That(OrderBookMapGrid.Row(238.42m), Is.EqualTo(5476));
            Assert.That(OrderBookMapGrid.Bottom(5476), Is.EqualTo(238.2365).Within(0.0001));
            Assert.That(OrderBookMapGrid.Bottom(5477), Is.EqualTo(238.4747).Within(0.0001));
        });
    }

    [Test]
    public void A_price_of_a_cheap_coin_is_in_a_row_below_zero()
    {
        Assert.That(OrderBookMapGrid.Row(0.004321m), Is.EqualTo(-5447));
    }

    [Test]
    public void The_rows_of_the_grid_are_the_same_for_every_price_of_one()
    {
        Assert.That(new[] { 238.2366m, 238.30m, 238.42m, 238.4746m }.Select(OrderBookMapGrid.Row), Is.All.EqualTo(5476));
    }
}