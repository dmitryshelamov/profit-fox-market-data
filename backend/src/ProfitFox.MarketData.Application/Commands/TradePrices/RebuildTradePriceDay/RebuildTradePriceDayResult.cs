namespace ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;

/// <summary>
///     What a command did: rebuilt a day from its archive, found a day without one, or found the file of a day that cannot be read, so the
///     command is sent again for the next day; or found no day to read for now.
/// </summary>
public enum RebuildTradePriceDayResult
{
    Rebuilt,
    NoArchive,
    Unreadable,
    NothingLeft
}