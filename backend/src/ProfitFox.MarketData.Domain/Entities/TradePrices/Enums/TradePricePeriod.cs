namespace ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

/// <summary>
///     A period of UTC whose rows by price are summed from shorter ones once it ends: an hour from its minutes, a day from its hours.
/// </summary>
public enum TradePricePeriod
{
    Hour,
    Day
}