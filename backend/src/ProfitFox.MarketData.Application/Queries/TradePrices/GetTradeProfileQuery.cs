using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     The profile of volume of the instrument over a period from the trades by price storage holds and the collection counted and did
///     not store yet; it asks no exchange.
/// </summary>
public sealed record GetTradeProfileQuery(Guid InstrumentId, ProfileWindow Window) : IRequest<TradeProfileInternal>;