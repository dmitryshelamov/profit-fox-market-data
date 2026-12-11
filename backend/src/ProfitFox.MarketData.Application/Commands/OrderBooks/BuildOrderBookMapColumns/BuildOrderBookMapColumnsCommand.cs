using MediatR;

using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;

/// <summary>
///     Builds the column of the period of <paramref name="Interval" /> that starts at <paramref name="Time" /> for every instrument with
///     columns of five minutes in it, from those columns, once the period ended, and stores them; a stored column is replaced.
/// </summary>
public sealed record BuildOrderBookMapColumnsCommand(MapInterval Interval, DateTimeOffset Time) : IRequest;