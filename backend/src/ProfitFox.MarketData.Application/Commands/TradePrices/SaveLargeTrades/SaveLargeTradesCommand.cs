using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.SaveLargeTrades;

/// <summary>
///     Stores the large taker orders taken since the last save, all together; an order stored already, as one a late fill changed, is
///     replaced. An order of an instrument, time and side comes once.
/// </summary>
public sealed record SaveLargeTradesCommand(IReadOnlyCollection<LargeTrade> Trades) : IRequest;