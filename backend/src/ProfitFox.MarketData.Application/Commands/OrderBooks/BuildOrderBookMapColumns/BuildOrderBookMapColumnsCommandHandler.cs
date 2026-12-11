using MediatR;

using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Application.Commands.OrderBooks.BuildOrderBookMapColumns;

/// <summary>
///     Reads the columns of five minutes of the period one instrument at a time, so a day of the whole market is never in memory at once,
///     and stores the columns built from them in one call.
/// </summary>
internal sealed class BuildOrderBookMapColumnsCommandHandler(IOrderBookMapRepository maps) : IRequestHandler<BuildOrderBookMapColumnsCommand>
{
    public async Task Handle(BuildOrderBookMapColumnsCommand request, CancellationToken cancellationToken)
    {
        DateTimeOffset until = request.Time + request.Interval.Length();
        var built = new List<OrderBookMapColumn>();

        foreach (Guid instrumentId in await maps.GetInstrumentsWithFiveMinutesAsync(request.Time, until, cancellationToken))
        {
            IReadOnlyList<OrderBookMapColumn> fiveMinutes = await maps.GetFiveMinutesAsync(instrumentId, request.Time, until, cancellationToken);

            if (OrderBookMapColumn.Combine(fiveMinutes, request.Interval, request.Time) is { } column)
            {
                built.Add(column);
            }
        }

        if (built.Count > 0)
        {
            await maps.SaveAsync(built, cancellationToken);
        }
    }
}