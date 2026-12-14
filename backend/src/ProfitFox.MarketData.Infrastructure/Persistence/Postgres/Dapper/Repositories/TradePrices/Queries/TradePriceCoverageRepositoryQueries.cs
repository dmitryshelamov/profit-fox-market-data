using System.Data;

using Dapper;

using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

internal static class TradePriceCoverageRepositoryQueries
{
    // The stored ranges that touch or overlap a new one, locked until the addition is over.
    private const string TouchedSql = """
                                      SELECT instrument_id AS "InstrumentId", from_time AS "FromTime", to_time AS "ToTime"
                                      FROM trade_price_coverage AS coverage
                                      WHERE EXISTS (
                                          SELECT
                                          FROM unnest(@InstrumentIds::uuid[], @Froms::timestamptz[], @Tos::timestamptz[]) AS added (instrument_id, from_time, to_time)
                                          WHERE coverage.instrument_id = added.instrument_id
                                              AND coverage.from_time <= added.to_time
                                              AND coverage.to_time >= added.from_time)
                                      FOR UPDATE
                                      """;

    private const string DeleteSql = """
                                     DELETE FROM trade_price_coverage AS coverage
                                     USING unnest(@InstrumentIds::uuid[], @Froms::timestamptz[]) AS stored (instrument_id, from_time)
                                     WHERE coverage.instrument_id = stored.instrument_id AND coverage.from_time = stored.from_time
                                     """;

    private const string InsertSql = """
                                     INSERT INTO trade_price_coverage (instrument_id, from_time, to_time)
                                     SELECT * FROM unnest(@InstrumentIds::uuid[], @Froms::timestamptz[], @Tos::timestamptz[])
                                     """;

    public static CommandDefinition Touched(IReadOnlyCollection<CoveredMinutes> added, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(TouchedSql, Ranges(added), transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition Delete(IReadOnlyCollection<CoveredMinutes> stored, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(DeleteSql, Ranges(stored), transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition Insert(IReadOnlyCollection<CoveredMinutes> merged, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(InsertSql, Ranges(merged), transaction, cancellationToken: cancellationToken);
    }

    private static DynamicParameters Ranges(IReadOnlyCollection<CoveredMinutes> ranges)
    {
        var columns = new DynamicParameters();
        columns.Add("InstrumentIds", ranges.Select(range => range.InstrumentId).ToArray());
        columns.Add("Froms", ranges.Select(range => range.From.ToUniversalTime()).ToArray());
        columns.Add("Tos", ranges.Select(range => range.To.ToUniversalTime()).ToArray());

        return columns;
    }
}