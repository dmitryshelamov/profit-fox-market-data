using MediatR;

using ProfitFox.MarketData.Application.Contracts.TradePrices;

namespace ProfitFox.MarketData.Application.Queries.TradePrices;

/// <summary>
///     The candles of the footprint of the instrument from the trades by price storage holds and the collection counted and did not
///     store yet; it asks no exchange.
/// </summary>
public sealed record GetFootprintQuery(Guid InstrumentId, FootprintWindow Window) : IRequest<FootprintInternal>;