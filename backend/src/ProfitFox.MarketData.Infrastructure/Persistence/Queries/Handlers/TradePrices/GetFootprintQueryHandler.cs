using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     Reads the candles of the window from the shortest source that holds them whole: 5m and 15m from the minutes, 1h and 4h from the
///     built hours, 1d from the built days, a period not built yet from what is shorter. The minutes the collection did not let go yet are
///     taken from memory, read before storage, and left out of what storage gives. A candle is covered when one range of the coverage holds all of it and it has ended.
/// </summary>
internal sealed class GetFootprintQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection, ILiveTradePrices live, TimeProvider time)
    : IRequestHandler<GetFootprintQuery, FootprintInternal>
{
    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="QueryRefusedException">A candle would have more rows than <see cref="FootprintWindow.MaxRows" />.</exception>
    public async Task<FootprintInternal> Handle(GetFootprintQuery request, CancellationToken cancellationToken)
    {
        FootprintWindow window = request.Window;
        TimeSpan length = window.Interval.Length();
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset newest = window.Interval.StartOf(window.Before is { } before ? before.AddTicks(-1) : now);
        DateTimeOffset from = newest - length * (window.Limit - 1);
        DateTimeOffset to = newest + length;
        bool days = window.Interval == CandleInterval.OneDay;
        bool hours = days || window.Interval is CandleInterval.OneHour or CandleInterval.FourHours;

        // Memory first: a minute saved after this is left out of storage and taken from here, so none counts twice or not at all.
        TradePriceMinute[] unsaved = [.. live.UnsavedMinutes(request.InstrumentId).Where(minute => minute.Time >= from && minute.Time < to)];
        TradePriceRowDb[] rows =
        [
            .. await connection.QueryAsync<TradePriceRowDb>(
                TradePriceSourceQueries.Rows(
                    request.InstrumentId,
                    from,
                    to,
                    length,
                    window.Step,
                    days,
                    hours,
                    FootprintWindow.MaxRows,
                    [.. unsaved.Select(minute => minute.Time)],
                    cancellationToken))
        ];
        var candles = new TradePriceBuckets(window.Step);

        foreach (TradePriceRowDb row in rows)
        {
            Refuse(row.Time is null);
            candles.Add(row);
        }

        foreach (TradePriceMinute minute in unsaved)
        {
            candles.Add(window.Interval.StartOf(minute.Time), minute);
        }

        Refuse(candles.HasMoreRowsThan(FootprintWindow.MaxRows));

        // Only an instrument of the catalog has trades, so the catalog is asked only when none came.
        if (candles.IsEmpty)
        {
            return await instruments.GetAsync(request.InstrumentId, cancellationToken) is null
                ? throw new InstrumentNotFoundException(request.InstrumentId)
                : new FootprintInternal([]);
        }

        CoveredRangeDb[] covered = [.. await connection.QueryAsync<CoveredRangeDb>(TradePriceSourceQueries.Coverage(request.InstrumentId, from, to, cancellationToken))];

        return new FootprintInternal(
            [
                .. candles.Times.OrderDescending()
                    .Select(start =>
                    {
                        (decimal buyVolume, decimal sellVolume, int buyCount, int sellCount, IReadOnlyList<TradePriceRowInternal> candleRows) = candles.Candle(start);
                        bool whole = start + length <= now && covered.Any(range => range.From <= start && range.To >= start + length);

                        return new FootprintCandleInternal(start, whole, buyVolume, sellVolume, buyCount, sellCount, candleRows);
                    })
            ]);
    }

    private static void Refuse(bool tooManyRows)
    {
        if (tooManyRows)
        {
            throw new QueryRefusedException($"The step is too small for the interval: a candle would have more than {FootprintWindow.MaxRows} rows.");
        }
    }
}