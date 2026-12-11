using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.OrderBooks;

namespace ProfitFox.MarketData.Presentation.Controllers;

[ApiController]
[Route("api/instruments/{instrumentId:guid}/order-book")]
public sealed class OrderBookController(ISender sender) : ControllerBase
{
    /// <summary>
    ///     The stored minutes of the order book of the instrument in <c>[from, to)</c>, oldest first; at most 1000 an answer. A window that
    ///     holds more gives in <c>continueFrom</c> the time to ask the rest from, null otherwise. A minute tells how many samples of the
    ///     collected book it has (60 at most, one a second) and the mean of each value over the samples it was in: the spread, the
    ///     slippage of a market buy and sell of 1000 of the quote asset, the reach of each side when the book does not show it whole, and in
    ///     <c>bands</c> the depth of each side 0.25, 0.5, 1, 2 and 5 % from the mid, in the quote asset. A value in no sample is null, as
    ///     the depth of a band wider than the reach of its side. Only the perpetual contracts of Bybit quoted in USDT have minutes, from when
    ///     their book was collected on; any other instrument gives none. An instrument the catalog does not have is a 404. With
    ///     <paramref name="interval" /> (5m, 15m, 1h, 4h or 1d, in UTC; <c>from</c> and <c>to</c> start intervals of it) an element of
    ///     <c>minutes</c> is an interval that starts at <c>time</c>: the samples of its minutes summed, and each value the mean of its
    ///     minutes weighted by their samples. An interval without minutes is not told; the interval that goes on is told with what is
    ///     stored of it so far. Any other interval, an empty one too, is a 400.
    /// </summary>
    [HttpGet("minutes")]
    [ProducesResponseType<OrderBookMinutesInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMinutes(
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

        OrderBookMinutesInternal minutes = await sender.Send(new GetOrderBookMinutesQuery(instrumentId, window), cancellationToken);

        return Ok(minutes);
    }
}