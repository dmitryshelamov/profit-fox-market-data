using MediatR;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMinutes;

/// <summary>
///     Stores the minutes of the order books that ended since the last save, all together; a minute stored already, as one whose save
///     failed and was sent again, is replaced. A minute of an instrument comes once.
/// </summary>
public sealed record SaveOrderBookMinutesCommand(IReadOnlyCollection<OrderBookMinute> Minutes) : IRequest;