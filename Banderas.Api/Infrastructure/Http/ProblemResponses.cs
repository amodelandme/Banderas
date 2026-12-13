using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The one place the API's error ProblemDetails get their shape (type, title, status, detail, instance), so
/// the exception handlers (<see cref="ExceptionHandling"/>, the domain ones and the features' own) and
/// controllers that answer an error themselves cannot drift apart.
/// </summary>
public static class ProblemResponses
{
    public const string ContentType = "application/problem+json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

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

    /// <summary>Writes a ProblemDetails as the response: its status, the problem content type and the body.</summary>
    public static async Task WriteAsync(HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status!.Value;
        context.Response.ContentType = ContentType;

        // Serialized as its runtime type, so a ValidationProblemDetails keeps its "errors".
        await context.Response.WriteAsync(
            JsonSerializer.Serialize(problem, problem.GetType(), JsonOptions)
        );
    }

    private static string TitleFor(int statusCode) =>
        statusCode switch
        {
            StatusCodes.Status400BadRequest => "Bad Request",
            StatusCodes.Status401Unauthorized => "Unauthorized",
            StatusCodes.Status403Forbidden => "Forbidden",
            StatusCodes.Status404NotFound => "Not Found",
            StatusCodes.Status409Conflict => "Conflict",
            StatusCodes.Status429TooManyRequests => "Too Many Requests",
            _ => "An error occurred",
        };
}
