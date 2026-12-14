using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     The large orders storage holds of the instrument summed by candles; it asks no exchange. A read below the turnover storage keeps
///     from is refused.
/// </summary>
public sealed record GetLargeTradeCandlesQuery(Guid InstrumentId, LargeTradeCandleWindow Window) : IRequest<LargeTradeCandlesInternal>;