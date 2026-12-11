namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     The rows of the map of every order book: one grid for all contracts and times, a row 0.1 % of the price wide, so a price always
///     falls in the row of the same number and columns of different hours lie on one another. A row starts at 1.001 to the power of its
///     number.
/// </summary>
public static class OrderBookMapGrid
{
    /// <summary>
    ///     How much wider each row is than the one below: 0.1 % of the price.
    /// </summary>
    public const decimal Step = 0.001m;

    /// <summary>
    ///     How far from the mid a sample puts its levels on the map: 10 % of the mid.
    /// </summary>
    public const decimal Range = 0.10m;

    private static readonly double LogBase = Math.Log(1 + (double)Step);

    /// <summary>
    ///     The number of the row of the price: <c>floor(ln(price) / ln(1.001))</c>.
    /// </summary>
    public static int Row(decimal price)
    {
        return (int)Math.Floor(Math.Log((double)price) / LogBase);
    }

    /// <summary>
    ///     The lowest price of the row.
    /// </summary>
    public static double Bottom(int row)
    {
        return Math.Exp(row * LogBase);
    }
}