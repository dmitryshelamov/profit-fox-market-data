using Dapper;

using MediatR;

using Npgsql;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Contracts;
using ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices.Queries;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     Reads the profile of the period from its whole days built, its whole hours built and its other minutes, as the footprint reads its
///     candles, so the profile is the sum of the rows of the footprint of the same period. The minutes the collection did not let go yet are
///     taken from memory, read before storage, and left out of what storage gives. The covered share counts the minutes that start in the period and are covered.
/// </summary>
internal sealed class GetTradeProfileQueryHandler(IInstrumentRepository instruments, NpgsqlConnection connection, ILiveTradePrices live)
    : IRequestHandler<GetTradeProfileQuery, TradeProfileInternal>
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="QueryRefusedException">The profile would have more rows than <see cref="ProfileWindow.MaxRows" />.</exception>
    public async Task<TradeProfileInternal> Handle(GetTradeProfileQuery request, CancellationToken cancellationToken)
    {
        ProfileWindow window = request.Window;

        // Memory first: a minute saved after this is left out of storage and taken from here, so none counts twice or not at all.
        TradePriceMinute[] unsaved =
            [.. live.UnsavedMinutes(request.InstrumentId).Where(minute => minute.Time >= window.From && minute.Time < window.To)];
        TradePriceRowDb[] rows =
        [
            .. await connection.QueryAsync<TradePriceRowDb>(
                TradePriceSourceQueries.Rows(
                    request.InstrumentId,
                    window.From,
                    window.To,
                    bucket: null,
                    window.Step,
                    days: true,
                    hours: true,
                    ProfileWindow.MaxRows,
                    [.. unsaved.Select(minute => minute.Time)],
                    cancellationToken))
        ];
        var profile = new TradePriceBuckets(window.Step);

        foreach (TradePriceRowDb row in rows)
        {
            Refuse(row.Time is null);
            profile.Add(row);
        }

        foreach (TradePriceMinute minute in unsaved)
        {
            profile.Add(window.From, minute);
        }

        Refuse(profile.HasMoreRowsThan(ProfileWindow.MaxRows));
        CoveredRangeDb[] covered =
            [.. await connection.QueryAsync<CoveredRangeDb>(TradePriceSourceQueries.Coverage(request.InstrumentId, window.From, window.To, cancellationToken))];

        // Only an instrument of the catalog has trades and coverage, so the catalog is asked only when neither came.
        if (profile.IsEmpty && covered.Length == 0)
        {
            return await instruments.GetAsync(request.InstrumentId, cancellationToken) is null
                ? throw new InstrumentNotFoundException(request.InstrumentId)
                : new TradeProfileInternal(CoveredShare: 0m, []);
        }

        return new TradeProfileInternal(CoveredShare(window, covered), profile.IsEmpty ? [] : profile.Candle(window.From).Rows);
    }

    // The minutes that start in the period and are covered, over all the minutes that start in it.
    private static decimal CoveredShare(ProfileWindow window, CoveredRangeDb[] covered)
    {
        DateTimeOffset first = CeilingMinute(window.From);
        long minutes = Minutes(first, window.To);

        if (minutes == 0)
        {
            return 0m;
        }

        long whole = covered.Sum(range => Minutes(CeilingMinute(range.From > first ? range.From : first), range.To < window.To ? range.To : window.To));

        return (decimal)whole / minutes;
    }

    // The minutes that start in [from, to), from a whole minute.
    private static long Minutes(DateTimeOffset from, DateTimeOffset to)
    {
        return to <= from ? 0 : (to - from).Ticks / Minute.Ticks + ((to - from).Ticks % Minute.Ticks == 0 ? 0 : 1);
    }

    private static DateTimeOffset CeilingMinute(DateTimeOffset time)
    {
        DateTimeOffset start = MinuteRange.StartOfMinute(time);

        return start == time ? start : start + Minute;
    }

    private static void Refuse(bool tooManyRows)
    {
        if (tooManyRows)
        {
            throw new QueryRefusedException($"The step is too small for the period: the profile would have more than {ProfileWindow.MaxRows} rows.");
        }
    }
}