namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Contracts;

/// <summary>
///     A minute of <c>order_book_minutes</c>, or the means of an interval of them, as a read gives it: the depths by band, narrowest
///     first.
/// </summary>
internal sealed record OrderBookMinuteDb
{
    public DateTimeOffset Time { get; init; }

    public int Samples { get; init; }

    public double? Spread { get; init; }

    public double? BuySlippage { get; init; }

    public double? SellSlippage { get; init; }

    public double? BidReach { get; init; }

    public double? AskReach { get; init; }

    public double? Bid0 { get; init; }

    public double? Bid1 { get; init; }

    public double? Bid2 { get; init; }

    public double? Bid3 { get; init; }

    public double? Bid4 { get; init; }

    public double? Ask0 { get; init; }

    public double? Ask1 { get; init; }

    public double? Ask2 { get; init; }

    public double? Ask3 { get; init; }

    public double? Ask4 { get; init; }
}