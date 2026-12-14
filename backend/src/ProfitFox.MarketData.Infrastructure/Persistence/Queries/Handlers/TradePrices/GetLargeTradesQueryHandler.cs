using Dapper;

using MediatR;

using Microsoft.Extensions.Options;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Contracts.TradePrices.Converters;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     Reads the stored large orders of the window. A page before a cursor gives the cursor of its last order when more are left; a
///     read after a cursor gives the cursor of its newest order, or the one it was given when nothing is newer, so a live feed goes on
///     from it; the largest orders give none.
/// </summary>
internal sealed class GetLargeTradesQueryHandler(
    IInstrumentRepository instruments,
    NpgsqlConnection connection,
    IOptionsMonitor<TradePriceStreamSettings> settings) : IRequestHandler<GetLargeTradesQuery, LargeTradesInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="QueryRefusedException">The least turnover is below the one storage keeps.</exception>
    public async Task<LargeTradesInternal> Handle(GetLargeTradesQuery request, CancellationToken cancellationToken)
    {
        LargeTradeWindow window = request.Window;
        LargeTradeReads.RefuseBelowStorage(window.MinTurnover, settings);

        // One order over the limit of a page tells that more are left.
        int limit = window.Top is null && window.After is null ? window.Limit + 1 : window.Limit;
        LargeTrade[] trades =
        [
            .. (await connection.QueryAsync<LargeTradeDb>(GetLargeTradesQueries.Trades(request.InstrumentId, window, limit, cancellationToken)))
                .Select(row => new LargeTrade(request.InstrumentId, row.Time, Enum.Parse<TradeSide>(row.Side), row.Price, row.Volume, row.Turnover, row.Fills))
        ];

        // Only an instrument of the catalog has orders, so the catalog is asked only when none came.
        if (trades.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        LargeTrade[] page = [.. trades.Take(window.Limit)];
        string? next = window switch
        {
            { Top: not null } => null,
            { After: { } after } => page.Length > 0 ? new LargeTradeCursor(page[^1].Time, page[^1].Side).ToString() : after.ToString(),
            _ => trades.Length > window.Limit ? new LargeTradeCursor(page[^1].Time, page[^1].Side).ToString() : null
        };

        return new LargeTradesInternal([.. page.Select(trade => trade.ToInternal())], next);
    }
}