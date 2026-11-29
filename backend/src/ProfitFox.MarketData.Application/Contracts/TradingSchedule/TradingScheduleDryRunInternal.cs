namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     What a dry run of a read of the trading schedule heard from T-Invest, none of it saved: the <see cref="Venue" /> asked, the types of
///     the intervals T-Invest named, each once, the <see cref="Days" /> as a read would save them, and <see cref="Rejection" />, why a read
///     would save none of them, null when it would.
/// </summary>
public sealed record TradingScheduleDryRunInternal(string Venue, IReadOnlyList<string> IntervalTypes, IReadOnlyList<TradingDayInternal> Days, string? Rejection);