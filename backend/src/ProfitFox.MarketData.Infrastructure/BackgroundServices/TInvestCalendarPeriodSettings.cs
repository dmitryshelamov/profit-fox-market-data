namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     A period of <see cref="TInvestTradingCalendarSettings" />: from <see cref="From" /> on, the continuous trading of the main session
///     goes from <see cref="MainStart" /> to <see cref="MainEnd" /> and the closing auction until <see cref="ClosingAuctionEnd" />, in
///     Moscow.
/// </summary>
public sealed class TInvestCalendarPeriodSettings
{
    public DateOnly From { get; init; }

    public TimeOnly MainStart { get; init; }

    public TimeOnly MainEnd { get; init; }

    public TimeOnly ClosingAuctionEnd { get; init; }
}