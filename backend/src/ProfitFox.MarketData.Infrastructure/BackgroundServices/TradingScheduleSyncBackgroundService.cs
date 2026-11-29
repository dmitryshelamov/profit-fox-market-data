using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Reads the trading schedule of T-Invest from now on for <see cref="TInvestTradingScheduleSettings.DaysAhead" /> days when the app
///     starts and then every <see cref="TradingScheduleSettings.IntervalMinutes" />, while <c>TradingSchedule:TInvest</c> is enabled. Until
///     there is a venue to read, none set and no listed share of the catalog with one, as before the first sync of the catalog, it tries again
///     in a minute. A failed read is logged by what it means and changes nothing stored; the next read comes after the interval. The settings
///     are read again before every read.
/// </summary>
internal sealed class TradingScheduleSyncBackgroundService(
    IServiceScopeFactory scopes,
    IOptionsMonitor<TradingScheduleSettings> settings,
    TimeProvider time,
    ILogger<TradingScheduleSyncBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan NoVenueRetry = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        TradingScheduleSettings schedule = settings.CurrentValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            // The wait starts with the read, so the reads keep to the interval however long one takes.
            DateTimeOffset started = time.GetUtcNow();
            var interval = TimeSpan.FromMinutes(schedule.IntervalMinutes);
            TimeSpan wait = schedule.TInvest.Enabled ? await SyncAsync(schedule.TInvest, interval, stoppingToken) : interval;

            await time.DelayUntilAsync(started + wait, stoppingToken);

            schedule = settings.CurrentOrLastValid(schedule, logger);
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