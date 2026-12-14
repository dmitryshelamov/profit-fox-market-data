using System.Data;

using Dapper;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

internal static class TradePricePeriodRepositoryQueries
{
    public static CommandDefinition Delete(TradePricePeriod period, DateTimeOffset time, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        (string table, string column, _, _, _) = Of(period);

        return new CommandDefinition(
            $"DELETE FROM {table} WHERE {column} = @Time",
            new { Time = time.ToUniversalTime() },
            transaction,
            cancellationToken: cancellationToken);
    }

    // The rows of the period summed by instrument and price over the rows of the shorter periods inside it.
    public static CommandDefinition Build(TradePricePeriod period, DateTimeOffset time, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        (string table, string column, string source, string sourceColumn, TimeSpan length) = Of(period);

        return new CommandDefinition(
            $"""
             INSERT INTO {table} (instrument_id, {column}, price, buy_volume, sell_volume, buy_count, sell_count)
             SELECT instrument_id, @Time, price, sum(buy_volume), sum(sell_volume), sum(buy_count), sum(sell_count)
             FROM {source}
             WHERE {sourceColumn} >= @Time AND {sourceColumn} < @End
             GROUP BY instrument_id, price
             """,
            new { Time = time.ToUniversalTime(), End = (time + length).ToUniversalTime() },
            transaction,
            cancellationToken: cancellationToken);
    }

    private static (string Table, string Column, string Source, string SourceColumn, TimeSpan Length) Of(TradePricePeriod period)
    {
        return period switch
        {
            TradePricePeriod.Hour => ("trade_price_hours", "hour", "trade_price_minutes", "minute", TimeSpan.FromHours(1)),
            TradePricePeriod.Day => ("trade_price_days", "day", "trade_price_hours", "hour", TimeSpan.FromDays(1)),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, "No such period of trades by price.")
        };
    }
}