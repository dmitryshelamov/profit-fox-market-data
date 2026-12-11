namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>OrderBookStream</c> section of the settings: whether the order books of the perpetual contracts of Bybit quoted in USDT are
///     collected, how many levels a side the subscription gives and how often the catalog is read again for contracts to subscribe to.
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
    ///     Off unless the settings turn it on.
    /// </summary>
    public ExchangeSyncSettings Bybit { get; init; } = new ExchangeSyncSettings();
}