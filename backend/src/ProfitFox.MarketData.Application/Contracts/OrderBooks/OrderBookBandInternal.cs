namespace ProfitFox.MarketData.Application.Contracts.OrderBooks;

/// <summary>
///     The depth of the buy and of the sell orders no farther than <see cref="Percent" /> percent of the mid from it, in the quote asset;
///     null for a side that does not reach as far.
/// </summary>
public sealed record OrderBookBandInternal(decimal Percent, double? Bid, double? Ask);