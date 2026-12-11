using Dapper;

using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.OrderBooks.Queries;

internal static class GetOrderBookMinutesQueries
{
    // The columns of the means, each with the name of its property: bid_025 ... bid_500 are Bid0 ... Bid4.
    private static readonly (string Column, string Property)[] Means =
    [
        ("spread", "Spread"),
        ("buy_slippage", "BuySlippage"),
        ("sell_slippage", "SellSlippage"),
        ("bid_reach", "BidReach"),
        ("ask_reach", "AskReach"),
        .. OrderBookSample.BandPercents.Select((percent, band) => ($"bid_{percent * 100:000}", $"Bid{band}")),
        .. OrderBookSample.BandPercents.Select((percent, band) => ($"ask_{percent * 100:000}", $"Ask{band}"))
    ];

    private static readonly string MinutesSql = $"""
                                                 SELECT time AS "Time",
                                                        samples AS "Samples",
                                                        {string.Join(",\n       ", Means.Select(mean => $"""{mean.Column} AS "{mean.Property}" """.TrimEnd()))}
                                                 FROM order_book_minutes
                                                 WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                                 ORDER BY time
                                                 LIMIT @Limit
                                                 """;

    // The stored minutes of the window by intervals of the interval, in UTC, an interval a row at its start: the samples summed, and each
    // value the mean of its minutes weighted by their samples, over the minutes it is in. An interval without stored minutes has no row.
    // time_bucket keeps the order of time, so the chunks are read in order and the read stops at the limit.
    private static readonly string IntervalsSql = $"""
                                                   SELECT time_bucket(@BucketSeconds * interval '1 second', time) AS "Time",
                                                          sum(samples)::integer AS "Samples",
                                                          {string.Join(",\n       ", Means.Select(Weighted))}
                                                   FROM order_book_minutes
                                                   WHERE instrument_id = @InstrumentId AND time >= @From AND time < @To
                                                   GROUP BY 1
                                                   ORDER BY 1
                                                   LIMIT @Limit
                                                   """;

    public static CommandDefinition Intervals(
        Guid instrumentId,
        PointWindow window,
        CandleInterval interval,
        int limit,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            IntervalsSql,
            new
            {
                InstrumentId = instrumentId,
                BucketSeconds = (int)interval.Length().TotalSeconds,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }

    public static CommandDefinition Minutes(Guid instrumentId, PointWindow window, int limit, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            MinutesSql,
            new
            {
                InstrumentId = instrumentId,
                From = window.From.ToUniversalTime(),
                To = window.To.ToUniversalTime(),
                Limit = limit
            },
            cancellationToken: cancellationToken);
    }

    private static string Weighted((string Column, string Property) mean)
    {
        return $"""sum({mean.Column} * samples) / nullif(sum(samples) FILTER (WHERE {mean.Column} IS NOT NULL), 0) AS "{mean.Property}" """.TrimEnd();
    }
}