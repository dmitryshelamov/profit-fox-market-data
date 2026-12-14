using System.Data;
using System.Globalization;

using Dapper;

using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradePrices.Queries;

internal static class TradePriceArchiveRepositoryQueries
{
    // A day whose file could not be read counts as marked until a day after it was checked.
    private const string MarkedSql = $"""
                                     SELECT day
                                     FROM trade_price_archive_days
                                     WHERE instrument_id = @InstrumentId AND day >= @From::date
                                         AND (state <> '{nameof(ArchiveDayState.Unreadable)}' OR checked_at >= @UnreadableSince)
                                     """;

    private const string MarkSql = """
                                   INSERT INTO trade_price_archive_days (instrument_id, day, state, checked_at)
                                   VALUES (@InstrumentId, @Day::date, @State, @CheckedAt)
                                   ON CONFLICT (instrument_id, day) DO UPDATE SET state = EXCLUDED.state, checked_at = EXCLUDED.checked_at
                                   """;

    // Everything of the day of the instrument: its minutes, large orders, hours and the day itself.
    private const string DeleteDaySql = """
                                        DELETE FROM trade_price_minutes WHERE instrument_id = @InstrumentId AND minute >= @Start AND minute < @End;
                                        DELETE FROM large_trades WHERE instrument_id = @InstrumentId AND time >= @Start AND time < @End;
                                        DELETE FROM trade_price_hours WHERE instrument_id = @InstrumentId AND hour >= @Start AND hour < @End;
                                        DELETE FROM trade_price_days WHERE instrument_id = @InstrumentId AND day = @Start;
                                        """;

    // The hours of the day of the instrument from its minutes, then the day from its hours, as the stream builds them for every
    // instrument.
    private const string BuildDaySql = """
                                       INSERT INTO trade_price_hours (instrument_id, hour, price, buy_volume, sell_volume, buy_count, sell_count)
                                       SELECT instrument_id, date_trunc('hour', minute, 'UTC'), price, sum(buy_volume), sum(sell_volume), sum(buy_count), sum(sell_count)
                                       FROM trade_price_minutes
                                       WHERE instrument_id = @InstrumentId AND minute >= @Start AND minute < @End
                                       GROUP BY instrument_id, date_trunc('hour', minute, 'UTC'), price;

                                       INSERT INTO trade_price_days (instrument_id, day, price, buy_volume, sell_volume, buy_count, sell_count)
                                       SELECT instrument_id, @Start, price, sum(buy_volume), sum(sell_volume), sum(buy_count), sum(sell_count)
                                       FROM trade_price_hours
                                       WHERE instrument_id = @InstrumentId AND hour >= @Start AND hour < @End
                                       GROUP BY instrument_id, price;
                                       """;

    public static CommandDefinition Marked(Guid instrumentId, DateOnly from, DateTimeOffset unreadableSince, CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            MarkedSql,
            new { InstrumentId = instrumentId, From = Text(from), UnreadableSince = unreadableSince.ToUniversalTime() },
            cancellationToken: cancellationToken);
    }

    public static CommandDefinition Mark(
        Guid instrumentId,
        DateOnly day,
        ArchiveDayState state,
        DateTimeOffset checkedAt,
        IDbTransaction? transaction,
        CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            MarkSql,
            new { InstrumentId = instrumentId, Day = Text(day), State = state.ToString(), CheckedAt = checkedAt.ToUniversalTime() },
            transaction,
            cancellationToken: cancellationToken);
    }

    public static CommandDefinition DeleteDay(Guid instrumentId, DateTimeOffset start, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(DeleteDaySql, Day(instrumentId, start), transaction, cancellationToken: cancellationToken);
    }

    public static CommandDefinition BuildDay(Guid instrumentId, DateTimeOffset start, IDbTransaction? transaction, CancellationToken cancellationToken)
    {
        return new CommandDefinition(BuildDaySql, Day(instrumentId, start), transaction, cancellationToken: cancellationToken);
    }

    private static object Day(Guid instrumentId, DateTimeOffset start)
    {
        return new { InstrumentId = instrumentId, Start = start.ToUniversalTime(), End = start.AddDays(1).ToUniversalTime() };
    }

    // A date goes as text, which Postgres reads as a date.
    private static string Text(DateOnly date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}