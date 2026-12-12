using Banderas.Api.Infrastructure.Http;
using Banderas.Evaluation;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>Evaluates a Flag in one Environment with the shared engine (Phase 2, ADR-0005).</summary>
[ApiController]
// Anonymous ON PURPOSE, and only until #126 (Phase 3, 4/6) puts the SdkKey scheme on this route: today's
// callers send no credential, and requiring a person's JWT here would be the wrong plane (ADR-0007).
// AnonymousEndpointTests allows this route by name, so removing it there is part of that ticket.
[AllowAnonymous]
[Route("api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate")]
public sealed class FlagEvaluationController : ControllerBase
{
    /// <summary>The ProblemDetails extension that carries the engine's error code on a 404.</summary>
    public const string ErrorCodeExtension = "errorCode";

    private readonly FlagEvaluationService _service;
    private readonly IValidator<EvaluateFlagRequest> _validator;

    public FlagEvaluationController(
        FlagEvaluationService service,
        IValidator<EvaluateFlagRequest> validator
    )
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>Evaluates a Flag for one user in one Environment.</summary>
    /// <remarks>
    /// Returns the Evaluation Detail: the Variation served, its value as real JSON, the Reason and, on
    /// Reason Error, an error code. Every result is a 200 except an unknown or archived Flag Key, which is a
    /// 404 with <c>errorCode: FlagNotFound</c>. On Reason Error there is no Variation and no value: apply
    /// your own default. A user has the same Bucket in every Environment.
    /// </remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="environment">The Environment key.</param>
    /// <param name="key">The Flag Key.</param>
    /// <param name="request">The user ID and roles, used exactly as sent.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The Evaluation Detail, including Reason Error.</response>
    /// <response code="400">
    /// Validation failed (for example a user ID or role with leading or trailing whitespace), or a route
    /// value is malformed.
    /// </response>
    /// <response code="404">
    /// No Project or Environment has this key, or no non-archived Flag has this Key
    /// (<c>errorCode: FlagNotFound</c>).
    /// </response>
    [HttpPost]
    [ProducesResponseType<FlagEvaluationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> EvaluateAsync(
        string project,
        string environment,
        string key,
        [FromBody] EvaluateFlagRequest request,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);
        RouteParameterGuard.ValidateEnvironmentKey(environment);
        RouteParameterGuard.ValidateFlagKey(key);

        ValidationResult validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        FlagEvaluationResponse detail = await _service.EvaluateAsync(
            project,
            environment,
            key,
            new EvaluationContext(request.UserId, request.Roles),
            ct
        );

        // OFREP maps FlagNotFound to 404. Every other result, Reason Error included, is a 200.
        if (detail.ErrorCode == EvaluationErrorCode.FlagNotFound)
        {
            return FlagNotFound(project, key);
        }

        return Ok(detail);
    }

    private ObjectResult FlagNotFound(string project, string key)
    {
        ProblemDetails problem = ProblemResponses.Create(
            HttpContext,
            StatusCodes.Status404NotFound,
            $"Project '{project}' has no Flag with key '{key}'."
        );
        problem.Extensions[ErrorCodeExtension] = nameof(EvaluationErrorCode.FlagNotFound);

        return ProblemResponses.ToResult(problem);
    }
}
