namespace ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

/// <summary>
///     The trades of an instrument at one price over a period: the volume of the base asset in trades the buyer started and in trades the
///     seller started, and how many trades of each side there were.
/// </summary>
public sealed record TradePriceRow
{
    public decimal Price { get; }

    public decimal BuyVolume { get; }

    public decimal SellVolume { get; }

    public int BuyCount { get; }

    public int SellCount { get; }

    public TradePriceRow(decimal price, decimal buyVolume, decimal sellVolume, int buyCount, int sellCount)
    {
        Price = price;
        BuyVolume = buyVolume;
        SellVolume = sellVolume;
        BuyCount = buyCount;
        SellCount = sellCount;
    }
}