namespace ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     A stored day of the trading with the venue whose schedule told it.
/// </summary>
public sealed record TInvestVenueTradingDay(string Venue, TInvestTradingDay Day);