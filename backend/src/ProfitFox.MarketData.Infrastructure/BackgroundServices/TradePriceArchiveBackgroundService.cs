using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradePrices.RebuildTradePriceDay;
using ProfitFox.MarketData.Application.Contracts.Instruments;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Rebuilds the days of the trades by price from the daily archives of trades of Bybit while <see cref="TradePriceArchiveSettings" />
///     enable Bybit: every day that ended, because the stream may have broken in it and the archive is whole, back to
///     <see cref="TradePriceArchiveSettings.HistoryDays" /> days ago. A round reads one file of every instrument the stream collects
///     (<see cref="TradePriceStreamBackgroundService.IsCollected" />), its newest day not rebuilt yet first,
///     <see cref="TradePriceArchiveSettings.Parallelism" /> files at a time, so fresh days come before old history and every instrument
///     moves on at the same pace; the large orders are those of <see cref="TradePriceStreamSettings.LargeTradeMinTurnover" />. Every file
///     is read through <see cref="BybitArchiveBandwidth" />, held to <see cref="TradePriceArchiveSettings.MegabitsPerSecond" /> as the
///     settings are at every read, so a change holds the files that are read as well. Rounds
///     follow one another while days are left; then the service waits <see cref="TradePriceArchiveSettings.IdleSeconds" />, by which a
///     new day may be published. The settings are read again before every round. A file that cannot be read leaves its day for a later
///     round and the round goes on; files of three instruments in a row that cannot be read, or an archive that is unavailable, stop the
///     round until the idle wait is over: one file is a fault of the file, three in a row with no file read between them are a fault of
///     the archive or of the network, and the other instruments would fail the same way.
/// </summary>
internal sealed class TradePriceArchiveBackgroundService(
    IServiceScopeFactory scopes,
    BybitArchiveBandwidth bandwidth,
    TradePriceMetrics metrics,
    IOptionsMonitor<TradePriceArchiveSettings> settings,
    IOptionsMonitor<TradePriceStreamSettings> stream,
    TimeProvider time,
    ILogger<TradePriceArchiveBackgroundService> logger) : BackgroundService
{
    // Files of this many instruments in a row that cannot be read tell that the archive itself is unavailable.
    private const int UnavailableAfter = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        TradePriceArchiveSettings archive = settings.CurrentValue;
        TradePriceStreamSettings collection = stream.CurrentValue;

        // The settings keep their last valid values, so the speed of a broken change is the one before it.
        bandwidth.Follow(() => settings.CurrentValue.MegabitsPerSecond);

        while (!stoppingToken.IsCancellationRequested)
        {
            bool hasMoreDays = archive.Bybit.Enabled && await RebuildRoundAsync(archive, collection.LargeTradeMinTurnover, stoppingToken);

            if (!hasMoreDays)
            {
                await Task.Delay(TimeSpan.FromSeconds(archive.IdleSeconds), time, stoppingToken);
            }

            archive = settings.CurrentOrLastValid(archive, logger);
            collection = stream.CurrentOrLastValid(collection, logger);
        }
    }

    // A round: one command for every collected instrument; whether any of them read a file, so more may be left.
    private async Task<bool> RebuildRoundAsync(TradePriceArchiveSettings archive, decimal largeTradeMinTurnover, CancellationToken stoppingToken)
    {
        IReadOnlyCollection<InstrumentInternal> instruments = await scopes.InstrumentsOrNoneAsync(Exchange.Bybit, logger, stoppingToken);
        DateTimeOffset now = time.GetUtcNow();
        DateOnly from = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-archive.HistoryDays);
        var hasMoreDays = 0;
        var unavailable = 0;
        var unreadableInARow = 0;

        await Parallel.ForEachAsync(
            instruments.Where(instrument =>
                instrument.DelistedAt is null && TradePriceStreamBackgroundService.IsCollected((BybitListedInstrumentInternal)instrument.Listing)),
            new ParallelOptions { MaxDegreeOfParallelism = archive.Parallelism, CancellationToken = stoppingToken },
            async (instrument, token) =>
            {
                if (Volatile.Read(ref unavailable) != 0)
                {
                    return;
                }

                try
                {
                    RebuildTradePriceDayResult result =
                        await scopes.SendAsync(new RebuildTradePriceDayCommand(instrument.Id, from, now, largeTradeMinTurnover), token);

                    if (result != RebuildTradePriceDayResult.NothingLeft)
                    {
                        Interlocked.Exchange(ref hasMoreDays, value: 1);
                    }

                    if (result == RebuildTradePriceDayResult.Unreadable)
                    {
                        metrics.ReadFailed();

                        if (Interlocked.Increment(ref unreadableInARow) >= UnavailableAfter && Interlocked.Exchange(ref unavailable, value: 1) == 0)
                        {
                            logger.LogError("Files of {Count} instruments in a row could not be read; the days by price go on after the idle wait.", UnavailableAfter);
                        }

                        return;
                    }

                    // Only an answer of the archive tells it is there; an instrument with nothing left to read did not ask it.
                    if (result != RebuildTradePriceDayResult.NothingLeft)
                    {
                        Interlocked.Exchange(ref unreadableInARow, value: 0);
                    }

                    if (result == RebuildTradePriceDayResult.Rebuilt)
                    {
                        metrics.Rebuilt();
                    }
                    else if (result == RebuildTradePriceDayResult.NoArchive)
                    {
                        metrics.NoArchive();
                    }
                }
                catch (TransientExchangeException exception) when (!token.IsCancellationRequested)
                {
                    metrics.ReadFailed();

                    if (Interlocked.Exchange(ref unavailable, value: 1) == 0)
                    {
                        logger.LogError(exception, "The archive of trades of Bybit is unavailable; the days by price go on after the idle wait.");
                    }
                }
                catch (Exception exception) when (!token.IsCancellationRequested)
                {
                    metrics.ReadFailed();
                    logger.LogError(exception, "Rebuilding a day by price of instrument {InstrumentId} from the archive failed.", instrument.Id);
                }
            });

        return hasMoreDays != 0 && unavailable == 0;
    }
}