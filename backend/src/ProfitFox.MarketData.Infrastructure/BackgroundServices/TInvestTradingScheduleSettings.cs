namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>TradingSchedule:TInvest</c> section: whether the background reads the schedule of the shares of T-Invest, which needs
///     <c>TInvestApi:Token</c>, of which venue and how far ahead, and the calendar of the past days T-Invest no longer tells.
/// </summary>
public sealed class TInvestTradingScheduleSettings
{
    public bool Enabled { get; init; }

    /// <summary>
    ///     The venue of T-Invest whose schedule is read, such as <c>MOEX</c>; empty, the default, for the venue of most listed shares of the
    ///     catalog. A switch for when the venue of most shares turns out not to be the right one.
    /// </summary>
    public string Exchange { get; init; } = "";

    /// <summary>
    ///     How many days from now each read asks for.
    /// </summary>
    public int DaysAhead { get; init; } = 7;

    public TInvestTradingCalendarSettings Calendar { get; init; } = new TInvestTradingCalendarSettings();
}