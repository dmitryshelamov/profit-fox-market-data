namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>OrderBookStream</c> section of the settings: whether the order books of the perpetual contracts of Bybit quoted in USDT are
///     collected, how many levels a side the subscription gives, how often the catalog is read again for contracts to subscribe to and
///     how often what the samples gave is saved.
/// </summary>
internal sealed class OrderBookStreamSettings
{
    public const string Section = "OrderBookStream";

    /// <summary>
    ///     The depths Bybit streams books of that the collection takes.
    /// </summary>
    public static readonly IReadOnlyCollection<int> Depths = [200, 1000];

    /// <summary>
    ///     Levels a side of every book: 200 or 1000. A change resubscribes every contract at the next read of the catalog.
    /// </summary>
    public int Depth { get; init; } = 1000;

    /// <summary>
    ///     Seconds between two reads of the catalog for contracts listed since the last one; the settings are read again before each.
    /// </summary>
    public int RefreshSeconds { get; init; } = 60;

    /// <summary>
    ///     Seconds between two saves of what the samples gave: the minutes that ended since the save before. A stop of the app loses the
    ///     samples of the minute that goes on.
    /// </summary>
    public int SaveSeconds { get; init; } = 5;

    /// <summary>
    ///     The share of the median value of the visible book over the last hour a level must be worth to become a wall.
    /// </summary>
    public decimal WallShare { get; init; } = 0.01m;

    /// <summary>
    ///     Seconds a level must stay worth the threshold on every sample to become a wall.
    /// </summary>
    public int WallMinSeconds { get; init; } = 60;

    /// <summary>
    ///     Seconds a wall must stand to go to storage; a wall that ended sooner is seen only in the book of now.
    /// </summary>
    public int WallKeepSeconds { get; init; } = 300;

    /// <summary>
    ///     The open walls a side of a book holds at most; a level past them is logged and becomes no wall.
    /// </summary>
    public int MaxWallsPerSide { get; init; } = 50;

    /// <summary>
    ///     Off unless the settings turn it on.
    /// </summary>
    public ExchangeSyncSettings Bybit { get; init; } = new ExchangeSyncSettings();
}