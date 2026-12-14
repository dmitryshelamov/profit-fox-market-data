using MediatR;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;

/// <summary>
///     Rebuilds from the archive of trades of Bybit the newest day of the instrument from <paramref name="From" /> on that is ready at
///     <paramref name="RequestedAt" /> and was not rebuilt yet: its minutes by price, its large orders of a turnover of
///     <paramref name="LargeTradeMinTurnover" /> or more, its hours and itself. One file a command.
/// </summary>
public sealed record RebuildTradePriceDayCommand(Guid InstrumentId, DateOnly From, DateTimeOffset RequestedAt, decimal LargeTradeMinTurnover)
    : IRequest<RebuildTradePriceDayResult>;