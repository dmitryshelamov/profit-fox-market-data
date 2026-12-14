using MediatR;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using ProfitFox.MarketData.Application.Contracts.TradePrices;
using ProfitFox.MarketData.Application.Queries.Candles;
using ProfitFox.MarketData.Application.Queries.TradePrices;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;

namespace ProfitFox.MarketData.Presentation.Controllers;

[ApiController]
[Route("api/instruments/{instrumentId:guid}/trades")]
public sealed class TradesController(ISender sender) : ControllerBase
{
    /// <summary>
    ///     The candles of the footprint of the instrument, of <paramref name="interval" /> (5m, 15m, 1h, 4h or 1d, in UTC; it must be
    ///     given), that open before <paramref name="before" />, or, without it, the candle that goes on first, with the trades counted and
    ///     not stored yet, and the candles before it; the newest first, at most <paramref name="limit" /> (100 by default, 300 at most).
    ///     A candle tells when it opens, <c>covered</c> when all its minutes were collected whole (never for the candle that goes on), the
    ///     volume in the base asset of the trades the buyers and the sellers started and how many of each, and in <c>rows</c> the same by
    ///     rows of prices <paramref name="step" /> wide, by ascending price, a row starting at a whole multiple of the step; without a step,
    ///     no rows. A candle without trades is not told. The perpetual contracts and spot pairs of Bybit quoted in USDT have trades by
    ///     price, for 90 days; any other instrument gives no candles. Another interval, a step not above zero, a limit out of its range,
    ///     or a step that would give a candle more than 2000 rows is a 400; an instrument the catalog does not have is a 404.
    /// </summary>
    [HttpGet("footprint")]
    [ProducesResponseType<FootprintInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetFootprint(
        Guid instrumentId,
        [FromQuery] string? interval,
        [FromQuery] decimal? step,
        [FromQuery] DateTimeOffset? before,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        if (!PointIntervals.TryRead(Request, interval, out CandleInterval? candles) || candles is not { } given)
        {
            return Problem(PointIntervals.Unknown, statusCode: StatusCodes.Status400BadRequest);
        }

        FootprintWindow window;

        try
        {
            window = new FootprintWindow(given, step, before, limit);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(await sender.Send(new GetFootprintQuery(instrumentId, window), cancellationToken));
    }

    /// <summary>
    ///     The profile of volume of the instrument over <c>[from, to)</c>, at most 90 days: in <c>rows</c> the volume in the base asset of
    ///     the trades the buyers and the sellers started and how many of each by rows of prices <paramref name="step" /> wide, by ascending
    ///     price, the trades counted and not stored yet among them, and in <c>coveredShare</c> the share of the minutes of the period
    ///     collected whole, from 0 to 1. It is the sum of the rows of the footprint of the same period at the same step. A period that does
    ///     not end after it starts or is longer than 90 days, a step not above zero, or one that would give more than 2000 rows is a 400; an
    ///     instrument the catalog does not have is a 404.
    /// </summary>
    [HttpGet("profile")]
    [ProducesResponseType<TradeProfileInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(
        Guid instrumentId,
        [FromQuery] [BindRequired] DateTimeOffset from,
        [FromQuery] [BindRequired] DateTimeOffset to,
        [FromQuery] [BindRequired] decimal step,
        CancellationToken cancellationToken)
    {
        ProfileWindow window;

        try
        {
            window = new ProfileWindow(from, to, step);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(await sender.Send(new GetTradeProfileQuery(instrumentId, window), cancellationToken));
    }

    /// <summary>
    ///     The large taker orders of the instrument of a turnover of <paramref name="minTurnover" /> or more in the quote asset, of
    ///     <paramref name="side" /> (<c>Buy</c> or <c>Sell</c>) or of both, in <c>[from, to)</c> where given. An order is the trades of one
    ///     side made at one millisecond: <c>time</c>, <c>side</c>, the mean <c>price</c>, the <c>volume</c> in the base asset, the
    ///     <c>turnover</c> and how many trades it took, <c>fills</c>. A page goes from the newest back, at most <paramref name="limit" />
    ///     (100 by default, 1000 at most), and <c>next</c> is the cursor to ask the rest with in <paramref name="before" />, null when none
    ///     is left. With <paramref name="after" />, the cursor of an order, it gives the orders after it, oldest first, as a live feed asks.
    ///     With <paramref name="top" /> (up to 2000) instead of a cursor and a limit, the orders of <c>[from, to)</c> with the largest
    ///     turnover, largest first, and no <c>next</c>. Storage keeps the orders from 10 000 of the quote asset up, by the settings, for 90
    ///     days: a turnover below that is a 400, as is a cursor that is not one or two ways of reading at once; an instrument the catalog
    ///     does not have is a 404.
    /// </summary>
    [HttpGet("large")]
    [ProducesResponseType<LargeTradesInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLarge(
        Guid instrumentId,
        [FromQuery] [BindRequired] decimal minTurnover,
        [FromQuery] TradeSide? side,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? before,
        [FromQuery] string? after,
        [FromQuery] int? limit,
        [FromQuery] int? top,
        CancellationToken cancellationToken)
    {
        LargeTradeCursor? beforeCursor = null;
        LargeTradeCursor? afterCursor = null;

        if ((before is not null && (beforeCursor = LargeTradeCursor.Parse(before)) is null)
            || (after is not null && (afterCursor = LargeTradeCursor.Parse(after)) is null))
        {
            return Problem("The cursor is not one a read of large orders gave.", statusCode: StatusCodes.Status400BadRequest);
        }

        LargeTradeWindow window;

        try
        {
            window = new LargeTradeWindow(minTurnover, side, from, to, beforeCursor, afterCursor, limit, top);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(await sender.Send(new GetLargeTradesQuery(instrumentId, window), cancellationToken));
    }

    /// <summary>
    ///     The large taker orders of the instrument of a turnover of <paramref name="minTurnover" /> or more summed by candles of
    ///     <paramref name="interval" /> (5m, 15m, 1h, 4h or 1d, in UTC; it must be given) that open before <paramref name="before" />, or,
    ///     without it, the candle that goes on and the candles before it: the turnover of the buys and of the sells and how many of each;
    ///     the newest first, at most <paramref name="limit" /> (300 by default, 1000 at most). A candle without large orders is not told.
    ///     Another interval, a limit out of its range or a turnover below the one storage keeps is a 400; an instrument the catalog does not
    ///     have is a 404.
    /// </summary>
    [HttpGet("large/candles")]
    [ProducesResponseType<LargeTradeCandlesInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLargeCandles(
        Guid instrumentId,
        [FromQuery] string? interval,
        [FromQuery] [BindRequired] decimal minTurnover,
        [FromQuery] DateTimeOffset? before,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        if (!PointIntervals.TryRead(Request, interval, out CandleInterval? candles) || candles is not { } given)
        {
            return Problem(PointIntervals.Unknown, statusCode: StatusCodes.Status400BadRequest);
        }

        LargeTradeCandleWindow window;

        try
        {
            window = new LargeTradeCandleWindow(given, minTurnover, before, limit);
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(await sender.Send(new GetLargeTradeCandlesQuery(instrumentId, window), cancellationToken));
    }

    /// <summary>
    ///     The large taker orders of the instrument of a turnover of <paramref name="minTurnover" /> or more over the last 60 seconds, 5
    ///     minutes, hour and 24 hours up to the answer, the orders counted and not stored yet among them: for each window its
    ///     <c>seconds</c>, the turnover of the buys and of the sells and how many of each. A turnover below the one storage keeps is a 400;
    ///     an instrument the catalog does not have is a 404.
    /// </summary>
    [HttpGet("large/sums")]
    [ProducesResponseType<LargeTradeSumsInternal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLargeSums(Guid instrumentId, [FromQuery] [BindRequired] decimal minTurnover, CancellationToken cancellationToken)
    {
        return Ok(await sender.Send(new GetLargeTradeSumsQuery(instrumentId, minTurnover), cancellationToken));
    }
}