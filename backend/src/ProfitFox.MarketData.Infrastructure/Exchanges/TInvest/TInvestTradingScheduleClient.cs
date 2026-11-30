using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Exchanges.TInvest.Converters;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.TInvest;

/// <summary>
///     Reads the trading schedule of a venue from <c>TradingSchedules</c> of the Invest API with the token of the settings, read before every
///     call: the channel and token of the catalog, outside <see cref="TInvestRequestGate" />, which counts only the requests of market data.
///     Every read logs the venue and the types of the intervals of each day, which tell whether the rule of the main session fits the venue.
///     A failure is told by what it means to the caller: a refusal with the code of T-Invest, a token it does not accept, a pause of the
///     requests, a transient failure (a cancel of the server and an unknown error among them) or an answer that cannot be the schedule (a
///     failure no retry mends, no day of the venue, a day without a date, a broken main session, two answers about one day); none is retried here, the next
///     read comes on its own. A read its caller cancels ends with <see cref="OperationCanceledException" />, not a failure of T-Invest.
/// </summary>
internal sealed class TInvestTradingScheduleClient(
    InstrumentsService.InstrumentsServiceClient instruments,
    IOptionsMonitor<TInvestApiSettings> settings,
    TimeProvider time,
    ILogger<TInvestTradingScheduleClient> logger) : ITInvestTradingScheduleClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <exception cref="NotSupportedException">TInvestApi:Token is not set; no call goes.</exception>
    public async Task<TInvestTradingSchedule> ReadAsync(string venue, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        Metadata headers = TInvestMetadata.Of(settings.CurrentValue, "The trading schedule of T-Invest is not read");
        var request = new TradingSchedulesRequest { Exchange = venue, From = Timestamp.FromDateTimeOffset(from), To = Timestamp.FromDateTimeOffset(to) };

        TradingSchedulesResponse response = await CallAsync(request, headers, cancellationToken);
        TradingSchedule[] schedules = [.. response.Exchanges.Where(schedule => string.Equals(schedule.Exchange, venue, StringComparison.OrdinalIgnoreCase))];

        TradingDay[] days = [.. schedules.SelectMany(schedule => schedule.Days)];

        // An answer that tells nothing of the venue is not a schedule without days: it may be a venue T-Invest does not know.
        if (days.Length == 0)
        {
            string others = string.Join(", ", response.Exchanges.Where(schedule => schedule.Days.Count > 0).Select(schedule => schedule.Exchange));

            throw new ExchangeAnswerUnusableException(
                $"T-Invest told no day of the venue {venue} from {from:O} to {to:O}" + (others.Length == 0 ? "." : $", only of {others}."));
        }

        foreach (TradingDay day in days)
        {
            logger.LogInformation(
                "T-Invest named {Date} ({NamedAt}) of {Venue} a trading day: {IsTradingDay}, with the intervals {Intervals}.",
                day.Date is null ? "no date" : TInvestTradingDayConverter.DateOf(day).ToString("O"),
                day.Date?.ToDateTimeOffset().ToString("O"),
                venue,
                day.IsTradingDay,
                string.Join(", ", day.Intervals.Select(Describe)));
        }

        TInvestTradingDay[] told = [.. days.Select(TInvestTradingDayConverter.ToDomain)];
        string[] repeated = [.. told.GroupBy(day => day.Date).Where(group => group.Count() > 1).Select(group => group.Key.ToString("O"))];

        // Two answers about one day leave it unknown which is right.
        if (repeated.Length > 0)
        {
            throw new ExchangeAnswerUnusableException($"T-Invest named the days {string.Join(", ", repeated)} of {venue} more than once.");
        }

        return new TInvestTradingSchedule(told, [.. days.SelectMany(day => day.Intervals).Select(interval => interval.Type).Distinct()]);
    }

    private async Task<TradingSchedulesResponse> CallAsync(TradingSchedulesRequest request, Metadata headers, CancellationToken cancellationToken)
    {
        try
        {
            return await instruments.TradingSchedulesAsync(request, headers, time.GetUtcNow().UtcDateTime + Timeout, cancellationToken);
        }
        catch (RpcException exception) when (exception.StatusCode is StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            // The caller cancelled the read, as a stop of the service does: a cancel, not a failure of T-Invest.
            throw new OperationCanceledException("The read of the trading schedule was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
            when (exception.StatusCode is StatusCode.InvalidArgument or StatusCode.FailedPrecondition or StatusCode.NotFound or StatusCode.OutOfRange)
        {
            // T-Invest puts the code of its error in the detail and its text in a trailer.
            throw new ExchangeRefusedException(exception.Status.Detail, exception.Trailers.GetValue("message"), exception);
        }
        catch (RpcException exception) when (exception.StatusCode is StatusCode.Unauthenticated or StatusCode.PermissionDenied)
        {
            throw new ExchangeTokenRejectedException($"T-Invest does not accept the token: {exception.Status.Detail}", exception);
        }
        catch (RpcException exception) when (exception.StatusCode is StatusCode.ResourceExhausted)
        {
            throw new ExchangePausedException(
                $"T-Invest limited the requests of instruments: {exception.Status.Detail}",
                time.GetUtcNow() + TInvestRequestGate.ResetOf(exception),
                exception);
        }
        catch (RpcException exception)
            when (exception.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.Internal or StatusCode.Aborted or StatusCode.Unknown
                  or StatusCode.Cancelled)
        {
            throw new TransientExchangeException($"T-Invest failed a read of the trading schedule: {exception.Status.Detail}", exception);
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Unimplemented, DataLoss and any other code a retry does not mend.
            throw new ExchangeAnswerUnusableException($"T-Invest failed a read of the trading schedule with {exception.StatusCode}: {exception.Status.Detail}", exception);
        }
    }

    private static string Describe(TradingInterval interval)
    {
        return $"{interval.Type} {interval.Interval?.StartTs?.ToDateTimeOffset():HH:mm}–{interval.Interval?.EndTs?.ToDateTimeOffset():HH:mm} UTC";
    }
}