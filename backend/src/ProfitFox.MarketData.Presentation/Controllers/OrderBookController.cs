using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.OrderBooks;

namespace ProfitFox.MarketData.Presentation.Controllers;

[ApiController]
[Route("api/instruments/{instrumentId:guid}/order-book")]
public sealed class OrderBookController(ISender sender) : ControllerBase
{
    /// <summary>
    ///     The order book of the instrument now, from the last sample of its collected book, a whole second of UTC in <c>time</c>: the best
    ///     prices <c>bid</c> and <c>ask</c>, the spread over the mid, the slippage of a market buy and sell of 1000 of the quote asset, the
    ///     reach of a side the book does not show whole, and in <c>bands</c> the depth of each side 0.25, 0.5, 1, 2 and 5 % from the mid, in
    ///     the quote asset; null for a band wider than the reach of its side. <c>wallThreshold</c> is what a level must be worth to become a
    ///     wall, null for the first hour of samples, and <c>walls</c> the walls that stand, from the farthest ask to the farthest bid, as
    ///     the history of walls tells them. The perpetual contracts of Bybit quoted in USDT have a book now without asking the exchange. A
    ///     spot pair of Bybit has one from a snapshot of 1000 levels a side Bybit gives on request, with the time Bybit took it, no threshold
    ///     and no walls; a snapshot serves five seconds, and a pair Bybit does not answer for is a 502. A book that is not collected, or any
    ///     other instrument, gives a <c>time</c> and values of null, no bands and no walls. An instrument the catalog does not have is a 404.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<OrderBookInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Get(Guid instrumentId, CancellationToken cancellationToken)
    {
        OrderBookInternal book;

        try
        {
            book = await sender.Send(new GetOrderBookQuery(instrumentId), cancellationToken);
        }
        catch (Exception exception) when (exception is TransientExchangeException or HttpRequestException)
        {
            // Only the book of a spot pair asks Bybit: one it did not give is a failure of the exchange, not of the service.
            return Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
        }

        return Ok(book);
    }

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

    /// <summary>
    ///     The walls of the order book of the instrument that stood in <c>[from, to)</c>: started before <c>to</c> and did not end before
    ///     <c>from</c>, from the latest start back; at most 1000 an answer. A window that holds more gives in <c>next</c> the cursor to ask
    ///     the rest with in <c>cursor</c>, null otherwise. A wall is one price level of a side, <c>bid</c> or <c>ask</c>, worth at least
    ///     1 % of the median value of the visible book over the hour for a minute; storage keeps the ones that stood five minutes or more,
    ///     for 90 days. Its sizes are in the base asset: placed, remaining, filled by trades against it, cancelled, and how many trades
    ///     filled it. <c>endedAt</c> and <c>end</c> are null while it stands; <c>end</c> is <c>filled</c>, <c>cancelled</c>,
    ///     <c>outOfView</c> or <c>lost</c>. <paramref name="minTurnover" /> leaves out the walls whose placed size times price is less, in
    ///     the quote asset, and <paramref name="minSeconds" /> the ones that stood shorter, an open wall counted up to now; neither counts
    ///     against the 1000. Only the perpetual contracts of Bybit quoted in USDT have walls; any other instrument gives none. A value below
    ///     zero, a window that does not end after it starts or a cursor that is not one is a 400; an instrument the catalog does not have is
    ///     a 404.
    /// </summary>
    [HttpGet("walls")]
    [ProducesResponseType<OrderBookWallsInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetWalls(
        Guid instrumentId,
        [FromQuery] [BindRequired] DateTimeOffset from,
        [FromQuery] [BindRequired] DateTimeOffset to,
        [FromQuery] decimal? minTurnover,
        [FromQuery] int? minSeconds,
        [FromQuery] string? cursor,
        CancellationToken cancellationToken)
    {
        WallCursor? after = null;

        if (cursor is not null && (after = WallCursor.Parse(cursor)) is null)
        {
            return Problem("The cursor is not one a read of walls gave.", statusCode: StatusCodes.Status400BadRequest);
        }

        WallWindow window;

        try
        {
            window = new WallWindow(from, to, minTurnover, minSeconds, after);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        OrderBookWallsInternal walls = await sender.Send(new GetOrderBookWallsQuery(instrumentId, window), cancellationToken);

        return Ok(walls);
    }

    /// <summary>
    ///     The columns of the map of the order book of the instrument, of <paramref name="interval" /> (5m, 15m, 1h, 4h or 1d, in UTC; it
    ///     must be given) in <c>[from, to)</c>, which start periods of it; oldest first, at most 200 an answer, and <c>continueFrom</c> the
    ///     time to ask the rest from, null when the answer gives all. A column tells, over its period, what the levels of each side were
    ///     worth on average in each row of the price, in whole units of the quote asset, the rows one after another up from
    ///     <c>bidFrom</c> and <c>askFrom</c>; row <c>n</c> holds the prices from 1.001 to the power of <c>n</c> up to the next row, and
    ///     <c>step</c> is that 0.001. A column has the levels no farther than 10 % from the mid of each sample. The columns of five minutes
    ///     are kept 10 days, of 15 minutes to 4 hours 90 days, of a day 730 days; the column of a period that goes on is not given. Only
    ///     the perpetual contracts of Bybit quoted in USDT have a map; any other instrument gives no columns. Another interval or none, or a
    ///     window that is not one, is a 400; an instrument the catalog does not have is a 404.
    /// </summary>
    [HttpGet("map")]
    [ProducesResponseType<OrderBookMapInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMap(
        Guid instrumentId,
        [FromQuery] string? interval,
        [FromQuery] [BindRequired] DateTimeOffset from,
        [FromQuery] [BindRequired] DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        if (!PointIntervals.TryRead(Request, interval, out CandleInterval? columns) || columns is not { } given)
        {
            return Problem(PointIntervals.Unknown, statusCode: StatusCodes.Status400BadRequest);
        }

        OrderBookMapWindow window;

        try
        {
            window = new OrderBookMapWindow(from, to, given);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        OrderBookMapInternal map = await sender.Send(new GetOrderBookMapQuery(instrumentId, window), cancellationToken);

        return Ok(map);
    }
}