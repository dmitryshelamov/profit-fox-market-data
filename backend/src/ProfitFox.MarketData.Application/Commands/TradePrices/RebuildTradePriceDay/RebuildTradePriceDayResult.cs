namespace ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;

/// <summary>
///     What a command did: rebuilt a day from its archive or found a day without one, so the command is sent again for the next day;
///     or found no day to read for now.
/// </summary>
public enum RebuildTradePriceDayResult
{
    Rebuilt,
    NoArchive,
    NothingLeft
}