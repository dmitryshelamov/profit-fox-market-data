using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.SaveTradePriceMinutes;

/// <summary>
///     Stores the minutes by price that closed since the last save, all together; a minute of an instrument comes once. A row stored
///     already, as of a minute whose save failed after storage took it, is replaced.
/// </summary>
public sealed record SaveTradePriceMinutesCommand(IReadOnlyCollection<TradePriceMinute> Minutes) : IRequest;