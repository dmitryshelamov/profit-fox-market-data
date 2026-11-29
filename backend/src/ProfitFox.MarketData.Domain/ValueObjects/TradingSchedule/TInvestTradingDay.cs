namespace ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     A day of the trading of the shares of T-Invest and its main session; none on a day without one, such as a holiday or a weekend.
///     <see cref="Date" /> is the day of the trading, the calendar day of Moscow for the shares of TQBR.
/// </summary>
public sealed record TInvestTradingDay(DateOnly Date, TInvestMainSession? MainSession);