namespace ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

/// <summary>
///     What makes a level of a book a wall and what is kept of it: the share of the median value of the visible book a level must be
///     worth, how long it must stay so, how many walls a side holds at most, and how long a wall must stand to go to storage.
/// </summary>
public sealed record WallRules
{
    /// <summary>
    ///     The threshold of a wall is this share of the median value of the visible book over the last hour.
    /// </summary>
    public decimal Share { get; }

    /// <summary>
    ///     A level becomes a wall once it is worth the threshold on every sample for this long.
    /// </summary>
    public TimeSpan MinDuration { get; }

    /// <summary>
    ///     A wall goes to storage once it stood this long; one that ended sooner never does.
    /// </summary>
    public TimeSpan KeepDuration { get; }

    /// <summary>
    ///     The open walls a side of a book holds at most.
    /// </summary>
    public int MaxPerSide { get; }

    public WallRules(decimal share, TimeSpan minDuration, TimeSpan keepDuration, int maxPerSide)
    {
        Share = share;
        MinDuration = minDuration;
        KeepDuration = keepDuration;
        MaxPerSide = maxPerSide;
    }
}