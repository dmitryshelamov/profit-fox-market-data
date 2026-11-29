namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     A day of the trading of the shares of T-Invest as the API shows it: its <see cref="MainSession" />, null when the day has none, and
///     who told of it. A day nobody told of is not shown at all, so a consumer that does not find a day does not trade on it.
/// </summary>
public sealed record TradingDayInternal(DateOnly Date, MainSessionInternal? MainSession, TradingDaySource Source);