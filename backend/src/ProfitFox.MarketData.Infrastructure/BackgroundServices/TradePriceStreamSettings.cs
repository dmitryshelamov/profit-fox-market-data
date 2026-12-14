namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The <c>TradePriceStream</c> section of the settings: whether the trades of the perpetual contracts and spot pairs of Bybit quoted
///     in USDT are collected by price, how late a trade may come into its minute, how long a minute whose save fails is kept to save
///     again, and from what turnover a taker order is stored on its own.
/// </summary>
internal sealed class TradePriceStreamSettings
{
    public const string Section = "TradePriceStream";

    /// <summary>
    ///     Seconds after the end of a minute that its late trades still come into it; then it is saved. From 1 to 30.
    /// </summary>
    public int LateSeconds { get; init; } = 5;

    /// <summary>
    ///     Minutes after its end a minute whose saves fail is kept to save again; then it is dropped, and its day is left to the archive.
    ///     From 2 to 60.
    /// </summary>
    public int KeepMinutes { get; init; } = 10;

    /// <summary>
    ///     The turnover in the quote asset from which a taker order is stored on its own; above zero.
    /// </summary>
    public decimal LargeTradeMinTurnover { get; init; } = 10_000m;

    /// <summary>
    ///     Off unless the settings turn it on.
    /// </summary>
    public ExchangeSyncSettings Bybit { get; init; } = new ExchangeSyncSettings();
}