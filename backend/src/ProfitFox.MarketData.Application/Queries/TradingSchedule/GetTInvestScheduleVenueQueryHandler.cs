using MediatR;

using ProfitFox.MarketData.Domain.Repositories;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

internal sealed class GetTInvestScheduleVenueQueryHandler(IInstrumentRepository instruments, ITInvestTradingDayRepository days)
    : IRequestHandler<GetTInvestScheduleVenueQuery, TInvestScheduleVenue?>
{
    public async Task<TInvestScheduleVenue?> Handle(GetTInvestScheduleVenueQuery request, CancellationToken cancellationToken)
    {
        return await TInvestScheduleVenue.SelectAsync(instruments, days, request.Setting, cancellationToken);
    }
}