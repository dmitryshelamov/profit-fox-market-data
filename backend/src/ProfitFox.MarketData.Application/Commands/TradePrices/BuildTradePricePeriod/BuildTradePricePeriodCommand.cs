using MediatR;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.BuildTradePricePeriod;

/// <summary>
///     Builds the rows by price of the <paramref name="Period" /> that starts at <paramref name="Time" /> for every instrument anew, from
///     the stored rows of its minutes (an hour) or of its hours (a day); what was built of it before is replaced.
/// </summary>
public sealed record BuildTradePricePeriodCommand(TradePricePeriod Period, DateTimeOffset Time) : IRequest;