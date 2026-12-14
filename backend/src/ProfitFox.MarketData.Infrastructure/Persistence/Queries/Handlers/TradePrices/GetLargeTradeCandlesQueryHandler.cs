using Dapper;

using MediatR;

using Microsoft.Extensions.Options;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     Sums the stored large orders of the window by its candles, the newest first.
/// </summary>
internal sealed class GetLargeTradeCandlesQueryHandler(
    IInstrumentRepository instruments,
    NpgsqlConnection connection,
    IOptionsMonitor<TradePriceStreamSettings> settings,
    TimeProvider time) : IRequestHandler<GetLargeTradeCandlesQuery, LargeTradeCandlesInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="QueryRefusedException">The least turnover is below the one storage keeps.</exception>
    public async Task<LargeTradeCandlesInternal> Handle(GetLargeTradeCandlesQuery request, CancellationToken cancellationToken)
    {
        LargeTradeCandleWindow window = request.Window;
        LargeTradeReads.RefuseBelowStorage(window.MinTurnover, settings);
        TimeSpan length = window.Interval.Length();
        DateTimeOffset newest = window.Interval.StartOf(window.Before is { } before ? before.AddTicks(-1) : time.GetUtcNow());
        LargeTradeSumDb[] candles =
        [
            .. await connection.QueryAsync<LargeTradeSumDb>(
                GetLargeTradeSumsQueries.Candles(
                    request.InstrumentId,
                    window.MinTurnover,
                    newest - length * (window.Limit - 1),
                    newest + length,
                    length,
                    cancellationToken))
        ];

        // Only an instrument of the catalog has orders, so the catalog is asked only when none came.
        if (candles.Length == 0 && await instruments.GetAsync(request.InstrumentId, cancellationToken) is null)
        {
            throw new InstrumentNotFoundException(request.InstrumentId);
        }

        return new LargeTradeCandlesInternal(
            [
                .. candles.OrderByDescending(candle => candle.Time)
                    .Select(candle => new LargeTradeCandleInternal(
                        candle.Time,
                        candle.BuyTurnover,
                        candle.SellTurnover,
                        (int)candle.BuyCount,
                        (int)candle.SellCount))
            ]);
    }
}