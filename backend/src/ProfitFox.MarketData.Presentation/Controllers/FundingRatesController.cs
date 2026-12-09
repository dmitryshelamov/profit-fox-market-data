using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using ProfitFox.MarketData.Application.Contracts.Funding;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.Funding;

namespace ProfitFox.MarketData.Presentation.Controllers;

[ApiController]
[Route("api/instruments/{instrumentId:guid}/funding-rate")]
public sealed class FundingRatesController(ISender sender) : ControllerBase
{
    /// <summary>
    ///     The stored points of the funding rate of the coming payment of the instrument in <c>[from, to)</c>, oldest first, each with
    ///     the time it was collected for; at most 1000 an answer. A window that holds more gives in <c>continueFrom</c> the time to ask
    ///     the rest from, null otherwise. Nothing is loaded from the exchange: an instrument without funding, or with none collected in
    ///     the window, gives no points. An instrument the catalog does not have is a 404. With <paramref name="interval" /> (5m, 15m, 1h, 4h
    ///     or 1d, in UTC; <c>from</c> and <c>to</c> start intervals of it) a point is an interval that starts at <c>time</c>, with the rate
    ///     of its last stored point. An interval without points is not told; the interval that goes on is told with its last point so
    ///     far, and at most 1000 intervals come an answer. Any other interval, an empty one too, is a 400.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<FundingRatePointsInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        Guid instrumentId,
        [FromQuery] [BindRequired] DateTimeOffset from,
        [FromQuery] [BindRequired] DateTimeOffset to,
        [FromQuery] string? interval,
        CancellationToken cancellationToken)
    {
        if (!PointIntervals.TryRead(Request, interval, out CandleInterval? pointInterval))
        {
            return Problem(PointIntervals.Unknown, statusCode: StatusCodes.Status400BadRequest);
        }

        PointWindow window;

        try
        {
            window = new PointWindow(from, to, pointInterval);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        FundingRatePointsInternal points = await sender.Send(new GetFundingRatesQuery(instrumentId, window), cancellationToken);

        return Ok(points);
    }
}