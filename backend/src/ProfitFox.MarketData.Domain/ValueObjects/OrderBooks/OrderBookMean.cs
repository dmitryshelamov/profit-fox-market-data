namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     The mean of a value over the samples it was in: a sample without the value, as a band wider than the reach of its side, does
///     not count. No sample with the value gives no mean.
/// </summary>
public sealed record OrderBookMean
{
    public static OrderBookMean None { get; } = new OrderBookMean(sum: 0, count: 0);

    public double Sum { get; }

    /// <summary>
    ///     The samples the value was in.
    /// </summary>
    public int Count { get; }

    public double? Value => Count == 0 ? null : Sum / Count;

    public OrderBookMean(double sum, int count)
    {
        Sum = sum;
        Count = count;
    }

    /// <summary>
    ///     The mean with the value of one more sample counted; none leaves it as it is.
    /// </summary>
    public OrderBookMean Add(decimal? value)
    {
        return value is { } known ? new OrderBookMean(Sum + (double)known, Count + 1) : this;
    }
}