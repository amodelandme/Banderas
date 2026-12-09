using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The one place the API's error ProblemDetails get their shape (type, title, status, detail, instance), so
/// <c>GlobalExceptionMiddleware</c> and controllers that answer an error themselves cannot drift apart.
/// </summary>
public static class ProblemResponses
{
    public const string ContentType = "application/problem+json";

    public static ProblemDetails Create(
        HttpContext context,
        int statusCode,
        string detail,
        string? title = null,
        string type = "about:blank"
    ) =>
        new()
        {
            Type = type,
            Title = title ?? TitleFor(statusCode),
            Status = statusCode,
            Detail = detail,
            Instance = context.Request.Path,
        };

    /// <summary>Wraps a ProblemDetails in a controller result with its status and content type.</summary>
    public static ObjectResult ToResult(ProblemDetails problem) =>
        new(problem) { StatusCode = problem.Status, ContentTypes = { ContentType } };

    private static string TitleFor(int statusCode) =>
        statusCode switch
        {
            StatusCodes.Status400BadRequest => "Bad Request",
            StatusCodes.Status404NotFound => "Not Found",
            StatusCodes.Status409Conflict => "Conflict",
            _ => "An error occurred",
        };
}
