using MediatR;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;

/// <summary>
///     Goes through the days of the instrument from the newest whose archive is due, two hours after its end, back to the start of the
///     request or to the day the contract was launched, and reads the first one neither rebuilt nor found without an archive. Its trades
///     are summed by the rules of the stream: by minute and price, and joined into taker orders. The day is replaced with them whole. A
///     day whose archive is not there yet is left for a later command, an older day goes on meanwhile; two days after its end it has
///     none, and is marked so: its minutes stay as the stream saved them. A day whose file cannot be read, as it breaks on the way or has a
///     line that is not a trade, is marked so and asked for again a day later; the next command goes on with an older day.
/// </summary>
internal sealed class RebuildTradePriceDayCommandHandler(
    IInstrumentRepository instruments,
    ITradePriceArchiveRepository days,
    IBybitTradeArchiveClient archive) : IRequestHandler<RebuildTradePriceDayCommand, RebuildTradePriceDayResult>
{
    // Bybit publishes the archive of a day one to two hours after the day ends.
    private static readonly TimeSpan Published = TimeSpan.FromHours(2);

    // A day whose archive is still not there this long after it ended has none.
    private static readonly TimeSpan NoArchive = TimeSpan.FromHours(48);

    // A day whose file could not be read is asked for again this long after.
    private static readonly TimeSpan Unreadable = TimeSpan.FromHours(24);

    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    public async Task<RebuildTradePriceDayResult> Handle(RebuildTradePriceDayCommand request, CancellationToken cancellationToken)
    {
        Instrument instrument = await instruments.GetAsync(request.InstrumentId, cancellationToken)
            ?? throw new InstrumentNotFoundException(request.InstrumentId);

        // Only Bybit has an archive of trades.
        if (instrument.Listing.Exchange != Exchange.Bybit)
        {
            return RebuildTradePriceDayResult.NothingLeft;
        }

        var listing = (BybitListedInstrument)instrument.Listing;
        DateOnly oldest = listing.LaunchTime is { } launched && DateOnly.FromDateTime(launched.UtcDateTime) > request.From
            ? DateOnly.FromDateTime(launched.UtcDateTime)
            : request.From;
        IReadOnlySet<DateOnly> marked = await days.GetMarkedDaysAsync(instrument.Id, oldest, request.RequestedAt - Unreadable, cancellationToken);

        for (DateOnly day = DateOnly.FromDateTime((request.RequestedAt - Published).UtcDateTime).AddDays(-1); day >= oldest; day = day.AddDays(-1))
        {
            if (marked.Contains(day))
            {
                continue;
            }

            DateTimeOffset start = Start(day);
            var minutes = TradePriceMinutes.Create(TimeSpan.Zero, start);
            var orders = TakerOrders.Create();
            var large = new Dictionary<(DateTimeOffset Time, TradeSide Side), LargeTrade>();
            DateTimeOffset second = start;

            long? read;

            try
            {
                read = await archive.ReadTradesAsync(
                    listing,
                    day,
                    trade =>
                    {
                        // The orders of the seconds before the trade are whole by now: the files go by time, as those of linear and spot
                        // checked on 2026-12-14 do.
                        if (trade.Time >= second + TimeSpan.FromSeconds(1))
                        {
                            second = trade.Time;
                            Take(orders, second, request.LargeTradeMinTurnover, large);
                        }

                        minutes.Count(instrument.Id, trade.Time, trade.Price, trade.Size, trade.TakerIsBuyer);
                        orders.Count(instrument.Id, trade.Time, trade.Price, trade.Size, trade.TakerIsBuyer);
                    },
                    cancellationToken);
            }
            catch (Exception exception) when (exception is TransientExchangeException or ExchangeAnswerUnusableException)
            {
                // The file of one day is not the archive: the older days go on, and this one is asked for again a day later.
                await days.MarkAsync(instrument.Id, day, ArchiveDayState.Unreadable, request.RequestedAt, cancellationToken);

                return RebuildTradePriceDayResult.Unreadable;
            }

            if (read is null)
            {
                if (request.RequestedAt < start.AddDays(1) + NoArchive)
                {
                    continue;
                }

                await days.MarkAsync(instrument.Id, day, ArchiveDayState.NoArchive, request.RequestedAt, cancellationToken);

                return RebuildTradePriceDayResult.NoArchive;
            }

            Take(orders, start.AddDays(2), request.LargeTradeMinTurnover, large);
            DateTimeOffset end = start.AddDays(1);
            await days.ReplaceDayAsync(
                instrument.Id,
                day,
                [.. minutes.Close(end.AddMinutes(1)).Where(minute => minute.Time >= start && minute.Time < end)],
                [.. large.Values.Where(trade => trade.Time >= start && trade.Time < end)],
                request.RequestedAt,
                cancellationToken);

            return RebuildTradePriceDayResult.Rebuilt;
        }

        return RebuildTradePriceDayResult.NothingLeft;
    }

    // An order taken again is whole again, so it replaces the one taken before; a fill far out of the order of the file, after its order
    // was forgotten, comes as an order of its own, smaller, and leaves the larger one as it is.
    private static void Take(
        TakerOrders orders,
        DateTimeOffset now,
        decimal minTurnover,
        Dictionary<(DateTimeOffset Time, TradeSide Side), LargeTrade> large)
    {
        foreach (LargeTrade trade in orders.Take(now, minTurnover))
        {
            if (!large.TryGetValue((trade.Time, trade.Side), out LargeTrade? taken) || trade.Turnover > taken.Turnover)
            {
                large[(trade.Time, trade.Side)] = trade;
            }
        }
    }

    private static DateTimeOffset Start(DateOnly day)
    {
        return new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }
}