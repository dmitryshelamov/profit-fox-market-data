using System.Data;

using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

internal static class TradePriceMinuteRepositoryQueries
{
    // The rows go as one array per column, so the minutes of the whole market are one statement; a stored row is replaced.
    private const string SaveSql = """
                                   INSERT INTO trade_price_minutes (instrument_id, minute, price, buy_volume, sell_volume, buy_count, sell_count)
                                   SELECT *
                                   FROM unnest(
                                       @InstrumentIds::uuid[],
                                       @Minutes::timestamptz[],
                                       @Prices::numeric[],
                                       @BuyVolumes::numeric[],
                                       @SellVolumes::numeric[],
                                       @BuyCounts::integer[],
                                       @SellCounts::integer[])
                                   ON CONFLICT (instrument_id, minute, price) DO UPDATE SET
                                       buy_volume = EXCLUDED.buy_volume,
                                       sell_volume = EXCLUDED.sell_volume,
                                       buy_count = EXCLUDED.buy_count,
                                       sell_count = EXCLUDED.sell_count
                                   """;

    public static CommandDefinition Save(IReadOnlyCollection<TradePriceMinute> minutes, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        (TradePriceMinute Minute, TradePriceRow Row)[] rows = [.. minutes.SelectMany(minute => minute.Rows, (minute, row) => (minute, row))];
        var columns = new DynamicParameters();
        columns.Add("InstrumentIds", rows.Select(row => row.Minute.InstrumentId).ToArray());
        columns.Add("Minutes", rows.Select(row => row.Minute.Time.ToUniversalTime()).ToArray());
        columns.Add("Prices", rows.Select(row => row.Row.Price).ToArray());
        columns.Add("BuyVolumes", rows.Select(row => row.Row.BuyVolume).ToArray());
        columns.Add("SellVolumes", rows.Select(row => row.Row.SellVolume).ToArray());
        columns.Add("BuyCounts", rows.Select(row => row.Row.BuyCount).ToArray());
        columns.Add("SellCounts", rows.Select(row => row.Row.SellCount).ToArray());

        return new CommandDefinition(SaveSql, columns, transaction, cancellationToken: cancellationToken);
    }
}