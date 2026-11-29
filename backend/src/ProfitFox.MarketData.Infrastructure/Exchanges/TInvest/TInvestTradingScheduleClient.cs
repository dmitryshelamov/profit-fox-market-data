using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Exchanges.TInvest.Converters;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.TInvest;

/// <summary>
///     Reads the trading schedule of a venue from <c>TradingSchedules</c> of the Invest API with the token of the settings, read before every
///     call: the channel and token of the catalog, outside <see cref="TInvestRequestGate" />, which counts only the requests of market data.
///     Every read logs the venue and the types of the intervals of each day, which tell whether the rule of the main session fits the venue.
///     A failure is told by what it means to the caller: a refusal with the code of T-Invest, a token it does not accept, a pause of the
///     requests or a transient failure; none is retried here, the next read comes on its own.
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

        if (schedules.Length == 0)
        {
            logger.LogWarning(
                "T-Invest told no schedule of the venue {Venue}, only of {Venues}.",
                venue,
                string.Join(", ", response.Exchanges.Select(schedule => schedule.Exchange)));
        }

        TradingDay[] days = [.. schedules.SelectMany(schedule => schedule.Days)];

        foreach (TradingDay day in days)
        {
            logger.LogInformation(
                "T-Invest named {Date} ({NamedAt}) of {Venue} a trading day: {IsTradingDay}, with the intervals {Intervals}.",
                TInvestTradingDayConverter.DateOf(day).ToString("O"),
                day.Date.ToDateTimeOffset().ToString("O"),
                venue,
                day.IsTradingDay,
                string.Join(", ", day.Intervals.Select(Describe)));
        }

        return new TInvestTradingSchedule(
            [.. days.Select(TInvestTradingDayConverter.ToDomain)],
            [.. days.SelectMany(day => day.Intervals).Select(interval => interval.Type).Distinct()]);
    }

    private async Task<TradingSchedulesResponse> CallAsync(TradingSchedulesRequest request, Metadata headers, CancellationToken cancellationToken)
    {
        try
        {
            return await instruments.TradingSchedulesAsync(request, headers, time.GetUtcNow().UtcDateTime + Timeout, cancellationToken);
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
            when (exception.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.Internal or StatusCode.Aborted)
        {
            throw new TransientExchangeException($"T-Invest failed a read of the trading schedule: {exception.Status.Detail}", exception);
        }
    }

    private static string Describe(TradingInterval interval)
    {
        return $"{interval.Type} {interval.Interval?.StartTs?.ToDateTimeOffset():HH:mm}–{interval.Interval?.EndTs?.ToDateTimeOffset():HH:mm} UTC";
    }
}