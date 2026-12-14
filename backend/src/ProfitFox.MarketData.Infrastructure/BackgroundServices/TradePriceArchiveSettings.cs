namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>TradePriceArchive</c> section of the settings: whether the days of the collected instruments are rebuilt from the archive of
///     trades of Bybit, how far back, how fast and how many files at a time it is read, and how long to wait when no day is left. Read
///     again before every round.
/// </summary>
internal sealed class TradePriceArchiveSettings
{
    public const string Section = "TradePriceArchive";

    /// <summary>
    ///     Days back from today whose archive is read; from 1 to 90, the days storage keeps.
    /// </summary>
    public int HistoryDays { get; init; } = 90;

    /// <summary>
    ///     The mean speed the archive is read at over the last ten seconds, in megabits a second; from 1 to 80.
    /// </summary>
    public int MegabitsPerSecond { get; init; } = 20;

    /// <summary>
    ///     Files read at the same time; from 1 to 8.
    /// </summary>
    public int Parallelism { get; init; } = 2;

    /// <summary>
    ///     Seconds to wait once no day is left to read, by which the archive of a new day may be published.
    /// </summary>
    public int IdleSeconds { get; init; } = 600;

    /// <summary>
    ///     Off unless the settings turn it on.
    /// </summary>
    public ExchangeSyncSettings Bybit { get; init; } = new ExchangeSyncSettings();
}