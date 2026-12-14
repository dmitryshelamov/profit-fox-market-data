using Dapper;

using MediatR;

using Microsoft.Extensions.Options;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     Sums the large orders of the four windows back from the clock of the app: the stored ones and the ones the collection counted
///     and did not store yet; an order memory tells is taken as memory tells it, not as storage holds it.
/// </summary>
internal sealed class GetLargeTradeSumsQueryHandler(
    IInstrumentRepository instruments,
    NpgsqlConnection connection,
    ILiveTradePrices live,
    IOptionsMonitor<TradePriceStreamSettings> settings,
    TimeProvider time) : IRequestHandler<GetLargeTradeSumsQuery, LargeTradeSumsInternal>
{
    private static readonly int[] Windows = [60, 300, 3600, 86400];

    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="QueryRefusedException">The least turnover is below the one storage keeps.</exception>
    public async Task<LargeTradeSumsInternal> Handle(GetLargeTradeSumsQuery request, CancellationToken cancellationToken)
    {
        LargeTradeReads.RefuseBelowStorage(request.MinTurnover, settings);
        DateTimeOffset now = time.GetUtcNow();
        LargeTrade[] memory = [.. live.UnsavedLargeTrades(request.InstrumentId, request.MinTurnover).Where(trade => trade.Time <= now)];
        LargeTradeSumDb[] stored =
        [
            .. await connection.QueryAsync<LargeTradeSumDb>(
                GetLargeTradeSumsQueries.Windows(request.InstrumentId, request.MinTurnover, now, Windows, memory, cancellationToken))
        ];

        LargeTradeSumInternal[] windows =
        [
            .. stored.Select(window =>
            {
                LargeTrade[] recent = [.. memory.Where(trade => trade.Time >= now.AddSeconds(-window.Seconds))];

                return new LargeTradeSumInternal(
                    window.Seconds,
                    window.BuyTurnover + recent.Where(trade => trade.Side == TradeSide.Buy).Sum(trade => trade.Turnover),
                    window.SellTurnover + recent.Where(trade => trade.Side == TradeSide.Sell).Sum(trade => trade.Turnover),
                    (int)window.BuyCount + recent.Count(trade => trade.Side == TradeSide.Buy),
                    (int)window.SellCount + recent.Count(trade => trade.Side == TradeSide.Sell));
            })
        ];

        // Only an instrument of the catalog has orders, so the catalog is asked only when none came.
        if (windows.All(window => window.BuyCount + window.SellCount == 0) && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        return new LargeTradeSumsInternal(windows);
    }
}