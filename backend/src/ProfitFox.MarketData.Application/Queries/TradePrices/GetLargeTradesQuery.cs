using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     The large orders storage holds of the instrument; it asks no exchange. Storage keeps the orders from the turnover of the settings
///     up, for 90 days; a read below that turnover is refused.
/// </summary>
public sealed record GetLargeTradesQuery(Guid InstrumentId, LargeTradeWindow Window) : IRequest<LargeTradesInternal>;