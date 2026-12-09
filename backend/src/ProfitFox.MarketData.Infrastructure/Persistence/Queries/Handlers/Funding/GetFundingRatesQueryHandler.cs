using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.Funding;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Funding;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.Funding.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.Funding.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.Funding;

/// <summary>
///     Reads the stored points of the window as they are, oldest first, or, when the window has an interval, the last point of each
///     interval at its start; it cuts the answer at <see cref="PointWindow.MaxPoints" /> rows.
/// </summary>
internal sealed class GetFundingRatesQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection)
    : IRequestHandler<GetFundingRatesQuery, FundingRatePointsInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    public async Task<FundingRatePointsInternal> Handle(GetFundingRatesQuery request, CancellationToken cancellationToken)
    {
        // One row over the limit tells that the window holds more, and is where the rest starts.
        CommandDefinition query = request.Window.Interval is { } interval
            ? GetFundingRatesQueries.Intervals(request.InstrumentId, request.Window, interval, PointWindow.MaxPoints + 1, cancellationToken)
            : GetFundingRatesQueries.Points(request.InstrumentId, request.Window, PointWindow.MaxPoints + 1, cancellationToken);
        FundingRatePointDb[] rows = [.. await connection.QueryAsync<FundingRatePointDb>(query)];

        // Only an instrument of the catalog has points, so the catalog is asked only when none came.
        if (rows.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        return new FundingRatePointsInternal(
            [.. rows.Take(PointWindow.MaxPoints).Select(row => new FundingRatePointInternal(row.Time, row.Rate))],
            rows.Length > PointWindow.MaxPoints ? rows[^1].Time : null);
    }
}