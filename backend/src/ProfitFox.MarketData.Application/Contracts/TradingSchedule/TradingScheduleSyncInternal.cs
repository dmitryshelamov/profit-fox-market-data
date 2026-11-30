namespace ProfitFox.MarketData.Application.Contracts.TradingSchedule;

/// <summary>
///     What a read of the trading schedule saved otherwise than T-Invest told, or did not hear: the <see cref="KeptSessions" />, the days
///     T-Invest named without a main session after their stored one had started, which kept it, and which a read with <c>force</c> of those
///     days replaces; <see cref="Untold" />, the last days of a read ahead T-Invest did not tell yet; and <see cref="UncheckedWeekdays" />,
///     the weekdays saved without a main session that too few weekdays came to tell from a venue whose intervals are of other types.
/// </summary>
public sealed record TradingScheduleSyncInternal(IReadOnlyList<DateOnly> KeptSessions, IReadOnlyList<DateOnly> Untold, IReadOnlyList<DateOnly> UncheckedWeekdays);