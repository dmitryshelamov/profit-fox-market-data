namespace ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     The hours of the main session in Moscow from <see cref="From" /> until the next period of the calendar starts: the continuous
///     trading from <see cref="MainStart" /> to <see cref="MainEnd" />, the closing auction until <see cref="ClosingAuctionEnd" />.
/// </summary>
public sealed record TInvestCalendarPeriod
{
    public DateOnly From { get; }

    public TimeOnly MainStart { get; }

    public TimeOnly MainEnd { get; }

    public TimeOnly ClosingAuctionEnd { get; }

    /// <exception cref="ArgumentException">The trading does not end after it starts, or the closing auction ends before the trading.</exception>
    public TInvestCalendarPeriod(DateOnly from, TimeOnly mainStart, TimeOnly mainEnd, TimeOnly closingAuctionEnd)
    {
        if (mainEnd <= mainStart)
        {
            throw new ArgumentException($"The main session of the period from {from:O} must end after it starts.", nameof(mainEnd));
        }

        if (closingAuctionEnd < mainEnd)
        {
            throw new ArgumentException($"The closing auction of the period from {from:O} cannot end before the continuous trading.", nameof(closingAuctionEnd));
        }

        From = from;
        MainStart = mainStart;
        MainEnd = mainEnd;
        ClosingAuctionEnd = closingAuctionEnd;
    }
}