using MediatR;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     The venue the schedule is read of now by <see cref="TInvestScheduleVenue" />, with <see cref="Setting" /> for the setting of the venue;
///     null when there is none.
/// </summary>
public sealed record GetTInvestScheduleVenueQuery(string? Setting) : IRequest<TInvestScheduleVenue?>;