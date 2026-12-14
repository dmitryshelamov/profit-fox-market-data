using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Presentation.ExceptionHandlers;

/// <summary>
///     Answers the failures the application tells by an exception, the same way for every endpoint: an instrument the catalog does not
///     have is a 404; a request the exchange refused is a 400 with the <c>code</c> of the exchange and its <c>text</c>, if it gave one; a
///     token the exchange does not accept or an answer that cannot be what it should be is a 502; an exchange that holds the requests or
///     is unavailable is a 503, with <c>Retry-After</c> when the end of the pause is known. Any other exception is left to the default
///     handling.
/// </summary>
internal sealed class ApplicationExceptionHandler(IProblemDetailsService problems, TimeProvider time) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int? status = exception switch
        {
            InstrumentNotFoundException => StatusCodes.Status404NotFound,
            QueryRefusedException => StatusCodes.Status400BadRequest,
            ExchangeRefusedException => StatusCodes.Status400BadRequest,
            ExchangeTokenRejectedException or ExchangeAnswerUnusableException => StatusCodes.Status502BadGateway,
            ExchangePausedException or TransientExchangeException => StatusCodes.Status503ServiceUnavailable,
            _ => null
        };

        if (status is null)
        {
            return false;
        }

        if (exception is ExchangePausedException paused)
        {
            double seconds = Math.Ceiling((paused.Until - time.GetUtcNow()).TotalSeconds);
            httpContext.Response.Headers.RetryAfter = Math.Max(val1: 1, (int)seconds).ToString();
        }

        httpContext.Response.StatusCode = status.Value;
        var problem = new ProblemDetails { Status = status, Detail = exception.Message };

        if (exception is ExchangeRefusedException refused)
        {
            problem.Extensions["code"] = refused.Code;
            problem.Extensions["text"] = refused.Text;
        }

        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, Exception = exception, ProblemDetails = problem });
    }
}