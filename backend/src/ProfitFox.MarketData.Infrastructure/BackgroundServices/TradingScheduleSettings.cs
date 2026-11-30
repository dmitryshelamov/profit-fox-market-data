namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>TradingSchedule</c> section of the settings: how often the trading schedule is read and what of T-Invest. It is read again
///     before every read of the background and on every request, so a saved change applies without a restart.
/// </summary>
public sealed class TradingScheduleSettings
{
    public const string Section = "TradingSchedule";

    /// <summary>
    ///     Minutes between two reads; the first runs when the app starts.
    /// </summary>
    public int IntervalMinutes { get; init; } = 60;

    public TInvestTradingScheduleSettings TInvest { get; init; } = new TInvestTradingScheduleSettings();
}