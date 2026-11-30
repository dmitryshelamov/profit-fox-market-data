namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     The main session of a day in UTC: the continuous trading from <see cref="Start" /> to <see cref="End" />, whose last minute candle
///     opens a minute before <see cref="End" />, then the closing auction until <see cref="ClosingAuctionEnd" />, whose price comes in the
///     candle between the two.
/// </summary>
public sealed record MainSessionInternal(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset ClosingAuctionEnd);