using Banderas.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// Answers a <see cref="BanderasValidationException"/> that carries field errors (checks that need stored
/// data, such as a config's Variation keys against the Flag's menu) with a 400
/// <see cref="ValidationProblemDetails"/>, the same shape as a validator's 400. One without field errors is
/// left to <see cref="BanderasExceptionHandler"/>, so <see cref="HttpSetup.AddHttp"/> registers this one first.
/// </summary>
internal sealed class ValidationExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        if (exception is not BanderasValidationException { Errors.Count: > 0 } validation)
        {
            return false;
        }

        await ProblemResponses.WriteAsync(
            httpContext,
            new ValidationProblemDetails(validation.Errors.ToDictionary(e => e.Key, e => e.Value))
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                Status = validation.StatusCode,
                Detail = validation.Message,
                Instance = httpContext.Request.Path,
            }
        );

        return true;
    }
}
