using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     The large orders of the instrument of a turnover of <paramref name="MinTurnover" /> or more over the last 60 seconds, 5 minutes,
///     hour and 24 hours up to the read, those the collection counted and did not store yet among them; it asks no exchange. A read below
///     the turnover storage keeps from is refused.
/// </summary>
public sealed record GetLargeTradeSumsQuery(Guid InstrumentId, decimal MinTurnover) : IRequest<LargeTradeSumsInternal>;