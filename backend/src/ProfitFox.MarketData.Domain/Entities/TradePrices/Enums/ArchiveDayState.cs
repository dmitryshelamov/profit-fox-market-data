namespace ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

/// <summary>
///     What the archive of trades gave a day of an instrument: its trades, which rebuilt the day; none, two days after the day ended; or a
///     file that could not be read, which is asked for again a day later.
/// </summary>
public enum ArchiveDayState
{
    Rebuilt,
    NoArchive,
    Unreadable
}