using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.OrderBooks.Queries;

internal static class OrderBookMinuteRepositoryQueries
{
    // The columns of the means after samples, each with the parameter of its array: the depths by band, the bid ones first.
    private static readonly (string Column, string Parameter)[] Means =
    [
        ("spread", "Spreads"),
        ("buy_slippage", "BuySlippages"),
        ("sell_slippage", "SellSlippages"),
        ("bid_reach", "BidReaches"),
        ("ask_reach", "AskReaches"),
        .. BandColumns("bid"),
        .. BandColumns("ask")
    ];

    // The minutes go as one array per column, so the minutes of the whole market are one statement; a stored minute is replaced.
    private static readonly string SaveSql = $"""
                                              INSERT INTO order_book_minutes (instrument_id, time, samples, {string.Join(", ", Means.Select(mean => mean.Column))})
                                              SELECT *
                                              FROM unnest(
                                                  @InstrumentIds::uuid[],
                                                  @Times::timestamptz[],
                                                  @Samples::smallint[],
                                                  {string.Join(",\n    ", Means.Select(mean => $"@{mean.Parameter}::double precision[]"))})
                                              ON CONFLICT (instrument_id, time) DO UPDATE SET
                                                  samples = EXCLUDED.samples,
                                                  {string.Join(",\n    ", Means.Select(mean => $"{mean.Column} = EXCLUDED.{mean.Column}"))}
                                              """;

    public static CommandDefinition Save(IReadOnlyCollection<OrderBookMinute> minutes, CancellationToken cancellationToken)
    {
        var columns = new DynamicParameters();
        columns.Add("InstrumentIds", minutes.Select(minute => minute.InstrumentId).ToArray());
        columns.Add("Times", minutes.Select(minute => minute.Time.ToUniversalTime()).ToArray());
        columns.Add("Samples", minutes.Select(minute => (short)minute.Samples).ToArray());
        columns.Add("Spreads", Values(minutes, minute => minute.Spread));
        columns.Add("BuySlippages", Values(minutes, minute => minute.BuySlippage));
        columns.Add("SellSlippages", Values(minutes, minute => minute.SellSlippage));
        columns.Add("BidReaches", Values(minutes, minute => minute.BidReach));
        columns.Add("AskReaches", Values(minutes, minute => minute.AskReach));

        for (var band = 0; band < OrderBookSample.BandPercents.Count; band++)
        {
            int index = band;
            columns.Add($"Bids{band}", Values(minutes, minute => minute.BidDepths[index]));
            columns.Add($"Asks{band}", Values(minutes, minute => minute.AskDepths[index]));
        }

        return new CommandDefinition(SaveSql, columns, cancellationToken: cancellationToken);
    }

    // bid_025 ... bid_500: the bands in hundredths of a percent.
    private static IEnumerable<(string Column, string Parameter)> BandColumns(string side)
    {
        string parameter = side == "bid" ? "Bids" : "Asks";

        return OrderBookSample.BandPercents.Select((percent, band) => ($"{side}_{percent * 100:000}", $"{parameter}{band}"));
    }

    private static double?[] Values(IReadOnlyCollection<OrderBookMinute> minutes, Func<OrderBookMinute, OrderBookMean> mean)
    {
        return [.. minutes.Select(minute => mean(minute).Value)];
    }
}