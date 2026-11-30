using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Application.Contracts.TradingSchedule.Converters;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Presentation.Controllers;

[ApiController]
[Route("api/trading-schedule")]
public sealed class TradingScheduleController(ISender sender, IOptionsMonitor<TradingScheduleSettings> settings, TimeProvider time) : ControllerBase
{
    /// <summary>
    ///     The days of the trading of the shares of T-Invest from <paramref name="from" /> to <paramref name="to" />, both included, at most
    ///     366, by date: each with its main session in UTC, or null when it has none, and who told of it, <c>exchange</c> or
    ///     <c>calendar</c>. A day nobody told of is left out. A period that ends before it starts or is longer is a 400.
    /// </summary>
    [HttpGet("tinvest")]
    [ProducesResponseType<IReadOnlyList<TradingDayInternal>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetTInvest([FromQuery] [BindRequired] DateOnly from, [FromQuery] [BindRequired] DateOnly to, CancellationToken cancellationToken)
    {
        TradingSchedulePeriod period;

        try
        {
            period = new TradingSchedulePeriod(from, to);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        IReadOnlyList<TradingDayInternal> days = await sender.Send(
            new GetTInvestTradingScheduleQuery(period, settings.CurrentValue.TInvest.Calendar.ToDomain(), time.GetUtcNow(), settings.CurrentValue.TInvest.Exchange),
            cancellationToken);

        return Ok(days);
    }

    /// <summary>
    ///     Checks the calendar of the settings against the stored minute candles of the instrument on the past days from
    ///     <paramref name="from" /> to <paramref name="to" /> it knows: the days it gives a main session without a candle in the continuous
    ///     trading, the days it gives none with candles in the hours of its period, and the days storage does not cover. It only reads; a
    ///     period that ends before it starts or is longer than 366 days is a 400, an instrument the catalog does not have a 404.
    /// </summary>
    [HttpGet("tinvest/calendar-check")]
    [ProducesResponseType<TradingCalendarCheckInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckTInvestCalendar(
        [FromQuery] [BindRequired] Guid instrumentId,
        [FromQuery] [BindRequired] DateOnly from,
        [FromQuery] [BindRequired] DateOnly to,
        CancellationToken cancellationToken)
    {
        TradingSchedulePeriod period;

        try
        {
            period = new TradingSchedulePeriod(from, to);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        TradingCalendarCheckInternal check = await sender.Send(
            new CheckTInvestTradingCalendarQuery(instrumentId, period, settings.CurrentValue.TInvest.Calendar.ToDomain(), time.GetUtcNow()),
            cancellationToken);

        return Ok(check);
    }

    /// <summary>
    ///     Reads the trading schedule from T-Invest now and saves its days: without a period, as the background does, from now on for
    ///     <c>TradingSchedule:TInvest:DaysAhead</c> days; with <paramref name="from" /> and <paramref name="to" />, those days, from now on when
    ///     the period starts today. With <paramref name="dryRun" /> it saves nothing and answers 200 with what T-Invest told: the venue, the
    ///     types of the intervals, the days as a read would save them and why a read would not save them, if it would not; only a dry run
    ///     takes <paramref name="exchange" />, a venue to try instead of the one the schedule is read of. A read that keeps a stored main session
    ///     that has started against an answer without one, leaves days ahead T-Invest did not tell yet or saves weekdays without a main session
    ///     no check could judge answers 200 with those dates, and 204 otherwise; with <paramref name="force" />, which only a read of named
    ///     days takes, it replaces the kept sessions. Without a token of T-Invest, or before the catalog has a venue to read, it is
    ///     a 400; a refusal of T-Invest is a 400 with its code; a token T-Invest does not accept or an answer that cannot be the schedule is a
    ///     502; a T-Invest that is unavailable or holds the requests is a 503.
    /// </summary>
    [HttpPost("tinvest/sync")]
    [ProducesResponseType<TradingScheduleDryRunInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<TradingScheduleSyncInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SyncTInvest(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] bool dryRun,
        [FromQuery] string? exchange,
        [FromQuery] bool force,
        CancellationToken cancellationToken)
    {
        if (force && (dryRun || from is null || to is null))
        {
            return Problem(
                "Only a read of named days takes force: it replaces the stored main sessions of those days that have started, and a dry run saves nothing.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!dryRun && !string.IsNullOrWhiteSpace(exchange))
        {
            return Problem(
                "Only a dry run takes an exchange: a read saves the days of the venue the schedule is read of, never of another.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        TInvestTradingScheduleSettings tinvest = settings.CurrentValue.TInvest;
        string? venue = string.IsNullOrWhiteSpace(exchange) ? tinvest.Exchange : exchange;
        DateTimeOffset now = time.GetUtcNow();
        SyncTInvestTradingScheduleCommand command;

        try
        {
            command = (from, to) switch
            {
                (null, null) => SyncTInvestTradingScheduleCommand.Ahead(now, tinvest.DaysAhead, venue),
                ({ } first, { } last) => SyncTInvestTradingScheduleCommand.ForDays(new TradingSchedulePeriod(first, last), now, venue),
                _ => throw new ArgumentException("A period names both from and to, or neither.")
            };
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            SyncTInvestTradingScheduleResult result = await sender.Send(command with { DryRun = dryRun, Force = force }, cancellationToken);

            if (result is not { Venue: { } read, Answer: { } answer })
            {
                return Problem(
                    "No venue to read the schedule of: TradingSchedule:TInvest:Exchange is empty and no listed share of the catalog has one; sync the catalog first.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            if (dryRun)
            {
                return Ok(answer.ToDryRunInternal(read, result.Rejection));
            }

            var told = new TradingScheduleSyncInternal(result.KeptSessions ?? [], result.Untold ?? [], result.UncheckedWeekdays ?? []);

            return told is { KeptSessions.Count: 0, Untold.Count: 0, UncheckedWeekdays.Count: 0 } ? NoContent() : Ok(told);
        }
        catch (NotSupportedException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}