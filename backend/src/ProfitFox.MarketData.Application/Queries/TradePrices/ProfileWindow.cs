namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     What a read of the profile of volume asks for: the trades of <c>[From, To)</c>, at most <see cref="MaxDays" /> days, by rows of
///     prices <see cref="Step" /> wide.
/// </summary>
public sealed record ProfileWindow
{
    public const int MaxDays = 90;

    /// <summary>
    ///     The most rows a profile may give; a step that would give more is refused.
    /// </summary>
    public const int MaxRows = 2000;

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public decimal Step { get; }

    /// <exception cref="ArgumentException">The period does not end after it starts or is longer than 90 days, or the step is below the least one.</exception>
    public ProfileWindow(DateTimeOffset from, DateTimeOffset to, decimal step)
    {
        if (to <= from)
        {
            throw new ArgumentException("The period must end after it starts.");
        }

        if (to - from > TimeSpan.FromDays(MaxDays))
        {
            throw new ArgumentException($"The period must not be longer than {MaxDays} days, the days storage keeps.");
        }

        if (step < FootprintWindow.MinStep)
        {
            throw new ArgumentException($"The step must be {FootprintWindow.MinStep} or more.");
        }

        From = from;
        To = to;
        Step = step;
    }
}