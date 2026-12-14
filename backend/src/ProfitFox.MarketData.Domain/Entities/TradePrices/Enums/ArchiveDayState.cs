namespace ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

/// <summary>
///     What the archive of trades gave a day of an instrument: its trades, which rebuilt the day, or none, two days after the day ended.
/// </summary>
public enum ArchiveDayState
{
    Rebuilt,
    NoArchive
}