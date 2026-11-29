using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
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
            new GetTInvestTradingScheduleQuery(period, settings.CurrentValue.TInvest.Calendar.ToDomain(), time.GetUtcNow()),
            cancellationToken);

        return Ok(days);
    }

    /// <summary>
    ///     Reads the trading schedule from T-Invest now and saves its days: without a period, as the background does, from now on for
    ///     <c>TradingSchedule:TInvest:DaysAhead</c> days; with <paramref name="from" /> and <paramref name="to" />, those days, from now on when
    ///     the period starts today. Without a token of T-Invest, or before the catalog has a venue to read, it is a 400; a refusal of T-Invest
    ///     is a 400 with its code; a token T-Invest does not accept or an answer without any main session is a 502; a T-Invest that is
    ///     unavailable or holds the requests is a 503.
    /// </summary>
    [HttpPost("tinvest/sync")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SyncTInvest([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        TInvestTradingScheduleSettings tinvest = settings.CurrentValue.TInvest;
        DateTimeOffset now = time.GetUtcNow();
        SyncTInvestTradingScheduleCommand command;

        try
        {
            command = (from, to) switch
            {
                (null, null) => SyncTInvestTradingScheduleCommand.Ahead(now, tinvest.DaysAhead, tinvest.Exchange),
                ({ } first, { } last) => SyncTInvestTradingScheduleCommand.ForDays(new TradingSchedulePeriod(first, last), now, tinvest.Exchange),
                _ => throw new ArgumentException("A period names both from and to, or neither.")
            };
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            SyncTInvestTradingScheduleResult result = await sender.Send(command, cancellationToken);

            return result.Venue is null
                ? Problem(
                    "No venue to read the schedule of: TradingSchedule:TInvest:Exchange is empty and no listed share of the catalog has one; sync the catalog first.",
                    statusCode: StatusCodes.Status400BadRequest)
                : NoContent();
        }
        catch (NotSupportedException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}