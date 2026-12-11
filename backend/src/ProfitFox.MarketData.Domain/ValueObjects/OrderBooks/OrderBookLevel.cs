namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     A price of an order book and how much of the base asset its orders hold there. A change of a book with a size of zero takes
///     the price out of it.
/// </summary>
public sealed record OrderBookLevel
{
    public decimal Price { get; }

    /// <summary>
    ///     In the base asset: BTC of BTCUSDT.
    /// </summary>
    public decimal Size { get; }

    public OrderBookLevel(decimal price, decimal size)
    {
        Price = price;
        Size = size;
    }
}