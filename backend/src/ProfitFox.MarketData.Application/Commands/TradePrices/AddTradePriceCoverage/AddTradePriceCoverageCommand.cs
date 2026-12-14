using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.AddTradePriceCoverage;

/// <summary>
///     Adds the minutes collected whole to the coverage of their instruments, all together; ranges that touch or overlap one another or
///     a stored one become one.
/// </summary>
public sealed record AddTradePriceCoverageCommand(IReadOnlyCollection<CoveredMinutes> Covered) : IRequest;