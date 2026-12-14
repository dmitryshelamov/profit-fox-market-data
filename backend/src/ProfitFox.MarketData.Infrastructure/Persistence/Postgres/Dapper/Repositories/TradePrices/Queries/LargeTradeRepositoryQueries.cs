using System.Data;

using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

internal static class LargeTradeRepositoryQueries
{
    // The orders go as one array per column, so the orders of a second of the whole market are one statement. A stored order is
    // replaced by a larger one, as an order a late fill made whole again; a smaller one, as a late fill of an order forgotten by then
    // that comes as an order of its own, leaves it as it is.
    private const string SaveSql = """
                                   INSERT INTO large_trades (instrument_id, time, side, price, volume, turnover, fills)
                                   SELECT *
                                   FROM unnest(
                                       @InstrumentIds::uuid[],
                                       @Times::timestamptz[],
                                       @Sides::text[],
                                       @Prices::numeric[],
                                       @Volumes::numeric[],
                                       @Turnovers::numeric[],
                                       @Fills::integer[])
                                   ON CONFLICT (instrument_id, time, side) DO UPDATE SET
                                       price = EXCLUDED.price,
                                       volume = EXCLUDED.volume,
                                       turnover = EXCLUDED.turnover,
                                       fills = EXCLUDED.fills
                                   WHERE EXCLUDED.turnover > large_trades.turnover
                                   """;

    public static CommandDefinition Save(IReadOnlyCollection<LargeTrade> trades, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        var columns = new DynamicParameters();
        columns.Add("InstrumentIds", trades.Select(trade => trade.InstrumentId).ToArray());
        columns.Add("Times", trades.Select(trade => trade.Time.ToUniversalTime()).ToArray());
        columns.Add("Sides", trades.Select(trade => trade.Side.ToString()).ToArray());
        columns.Add("Prices", trades.Select(trade => trade.Price).ToArray());
        columns.Add("Volumes", trades.Select(trade => trade.Volume).ToArray());
        columns.Add("Turnovers", trades.Select(trade => trade.Turnover).ToArray());
        columns.Add("Fills", trades.Select(trade => trade.Fills).ToArray());

        return new CommandDefinition(SaveSql, columns, transaction, cancellationToken: cancellationToken);
    }
}