using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMapColumns;

/// <summary>
///     Stores the columns of five minutes of the maps that ended since the last save, all together; a stored column is replaced. A column
///     comes once.
/// </summary>
public sealed record SaveOrderBookMapColumnsCommand(IReadOnlyCollection<OrderBookMapColumn> Columns) : IRequest;