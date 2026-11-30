using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Reads the trading schedule of T-Invest from now on for <see cref="TInvestTradingScheduleSettings.DaysAhead" /> days when the app
///     starts and then every <see cref="TradingScheduleSettings.IntervalMinutes" />, while <c>TradingSchedule:TInvest</c> is enabled. Until
///     there is a venue to read, none set and no listed share of the catalog with one, as before the first sync of the catalog, it tries again
///     in a minute. A failed read is logged by what it means and changes nothing stored; the next read comes after the interval. While it
///     waits, it reads the settings and the venue to read again every minute, and reads at once when the venue is no longer the one of its
///     last read, failed or not: the query answers today and the days ahead only of the venue read now, so a new setting or a new venue of
///     most shares would leave the consumers without them until the interval is over. A read of a new venue that fails waits for the
///     interval, as any failed read. The days of a read ahead T-Invest did not tell yet and the weekdays saved without a main session that
///     no check could judge are warnings.
/// </summary>
internal sealed class TradingScheduleSyncBackgroundService(
    IServiceScopeFactory scopes,
    IOptionsMonitor<TradingScheduleSettings> settings,
    TimeProvider time,
    ILogger<TradingScheduleSyncBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan NoVenueRetry = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan VenueCheck = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        TradingScheduleSettings schedule = settings.CurrentValue;
        string? read = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            // The wait starts with the read, so the reads keep to the interval however long one takes.
            DateTimeOffset started = time.GetUtcNow();
            var interval = TimeSpan.FromMinutes(schedule.IntervalMinutes);
            TimeSpan wait = interval;

            if (schedule.TInvest.Enabled)
            {
                read = await VenueOrNoneAsync(schedule.TInvest, stoppingToken) ?? read;
                wait = await SyncAsync(schedule.TInvest, interval, stoppingToken);
            }

            schedule = await WaitAsync(started + wait, schedule, read, stoppingToken);
        }
    }

    // Waits until the moment a minute at a time and gives the settings as they are then; ends early when the venue to read is no longer
    // the venue of the last read.
    private async Task<TradingScheduleSettings> WaitAsync(DateTimeOffset until, TradingScheduleSettings schedule, string? read, CancellationToken stoppingToken)
    {
        while (time.GetUtcNow() < until)
        {
            DateTimeOffset check = time.GetUtcNow() + VenueCheck;

            await time.DelayUntilAsync(check < until ? check : until, stoppingToken);

            schedule = settings.CurrentOrLastValid(schedule, logger);

            if (time.GetUtcNow() < until
                && schedule.TInvest.Enabled
                && read is not null
                && await VenueOrNoneAsync(schedule.TInvest, stoppingToken) is { } venue
                && venue != read)
            {
                logger.LogInformation("The trading schedule of T-Invest is read of {Venue} now, not of {Read}; it is read at once.", venue, read);

                break;
            }
        }

        return schedule;
    }

    // The venue a read would read now; none when there is none or it cannot be told, which is logged.
    private async Task<string?> VenueOrNoneAsync(TInvestTradingScheduleSettings tinvest, CancellationToken stoppingToken)
    {
        try
        {
            TInvestScheduleVenue? venue = await scopes.SendAsync(new GetTInvestScheduleVenueQuery(tinvest.Exchange), stoppingToken);

            return venue?.Name;
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Telling the venue of the trading schedule of T-Invest failed.");

            return null;
        }
    }

    // How long to wait for the next read: a minute while there is no venue, the interval otherwise. An escaping exception would stop the
    // host, so every failure is logged here.
    private async Task<TimeSpan> SyncAsync(TInvestTradingScheduleSettings tinvest, TimeSpan interval, CancellationToken stoppingToken)
    {
        try
        {
            SyncTInvestTradingScheduleResult result = await scopes.SendAsync(
                SyncTInvestTradingScheduleCommand.Ahead(time.GetUtcNow(), tinvest.DaysAhead, tinvest.Exchange),
                stoppingToken);

            if (result.Venue is null)
            {
                logger.LogWarning(
                    "The trading schedule of T-Invest is not read: TradingSchedule:TInvest:Exchange is empty and no listed share of the catalog has a venue "
                    + "yet; the next try is in a minute.");

                return NoVenueRetry;
            }

            logger.LogInformation(
                "Read the trading schedule of T-Invest on {Venue}: {Days} days saved; {SharesOnVenue} listed shares of the catalog are on the venue, "
                + "{SharesElsewhere} on others.",
                result.Venue,
                result.Days,
                result.SharesOnVenue,
                result.SharesElsewhere);

            if (result.Untold is { Count: > 0 } untold)
            {
                logger.LogWarning(
                    "T-Invest did not tell {Dates} of {Venue} yet, the last days of the read ahead; they are read again with the next read.",
                    string.Join(", ", untold.Select(date => date.ToString("O"))),
                    result.Venue);
            }

            if (result.UncheckedWeekdays is { Count: > 0 } weekdays)
            {
                logger.LogWarning(
                    "T-Invest named the weekdays {Dates} of {Venue} without a main session, and too few weekdays came to tell holidays from intervals "
                    + "of other types; they are saved as told. The types of the intervals: {Types}.",
                    string.Join(", ", weekdays.Select(date => date.ToString("O"))),
                    result.Venue,
                    result.Answer is { IntervalTypes.Count: > 0 } answer ? string.Join(", ", answer.IntervalTypes) : "none");
            }

            if (result.KeptSessions is { Count: > 0 } kept)
            {
                logger.LogWarning(
                    "T-Invest named {Dates} without a main session after the stored one had started; the stored main sessions are kept.",
                    string.Join(", ", kept.Select(date => date.ToString("O"))));
            }

            if (result.SharesElsewhere > 0)
            {
                logger.LogWarning(
                    "{SharesElsewhere} listed shares of the catalog are on venues other than {Venue}, whose schedule is taken for theirs.",
                    result.SharesElsewhere,
                    result.Venue);
            }
        }
        catch (ExchangeRefusedException exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "T-Invest refused the read of the trading schedule with the code {Code}: {Text}", exception.Code, exception.Text);
        }
        catch (ExchangeTokenRejectedException exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "T-Invest does not accept the token; the trading schedule is not read.");
        }
        catch (ExchangeAnswerUnusableException exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The trading schedule of T-Invest is not saved: {Reason}", exception.Message);
        }
        catch (Exception exception) when (exception is ExchangePausedException or TransientExchangeException && !stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "T-Invest is unavailable for the read of the trading schedule: {Reason}", exception.Message);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The read of the trading schedule of T-Invest failed.");
        }

        return interval;
    }
}