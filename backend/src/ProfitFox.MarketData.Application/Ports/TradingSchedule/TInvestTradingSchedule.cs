using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Application.Ports.TradingSchedule;

/// <summary>
///     What T-Invest told of the schedule of a venue: its days, and the types of the intervals it named in them, each once, which the domain
///     does not keep but a failed read reports.
/// </summary>
public sealed record TInvestTradingSchedule(IReadOnlyList<TInvestTradingDay> Days, IReadOnlyList<string> IntervalTypes);