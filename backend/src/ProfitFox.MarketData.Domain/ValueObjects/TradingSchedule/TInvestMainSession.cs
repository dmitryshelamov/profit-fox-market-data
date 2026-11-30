namespace ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

/// <summary>
///     The main session of a day of the shares of T-Invest: the continuous trading from <see cref="Start" /> to <see cref="End" />, then the
///     closing auction until <see cref="ClosingAuctionEnd" />, the end of the trading when there is no auction. The morning and evening
///     sessions, the weekend session and the hours of the dealer are not in it.
/// </summary>
public sealed record TInvestMainSession
{
    public DateTimeOffset Start { get; }

    /// <summary>
    ///     The end of the continuous trading: its last minute candle opens a minute before.
    /// </summary>
    public DateTimeOffset End { get; }

    public DateTimeOffset ClosingAuctionEnd { get; }

    /// <exception cref="ArgumentException">The trading does not end after it starts, or the closing auction ends before the trading.</exception>
    public TInvestMainSession(DateTimeOffset start, DateTimeOffset end, DateTimeOffset closingAuctionEnd)
    {
        if (end <= start)
        {
            throw new ArgumentException($"The main session must end after it starts; it starts at {start:O} and ends at {end:O}.", nameof(end));
        }

        if (closingAuctionEnd < end)
        {
            throw new ArgumentException(
                $"The closing auction cannot end before the continuous trading; the trading ends at {end:O} and the auction at {closingAuctionEnd:O}.",
                nameof(closingAuctionEnd));
        }

        Start = start;
        End = end;
        ClosingAuctionEnd = closingAuctionEnd;
    }
}