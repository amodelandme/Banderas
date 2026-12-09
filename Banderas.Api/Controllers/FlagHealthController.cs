using Banderas.Api.Helpers;
using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Controllers;

/// <summary>The AI health analysis of one Project (Phase 2).</summary>
[ApiController]
[Route("api/v1/projects/{project}/health-analysis")]
public sealed class FlagHealthController : ControllerBase
{
    private readonly IFlagHealthService _service;
    private readonly IValidator<ProjectHealthAnalysisRequest> _validator;

    public FlagHealthController(
        IFlagHealthService service,
        IValidator<ProjectHealthAnalysisRequest> validator
    )
    {
        _service = service;
        _validator = validator;
    }

    /// <summary>Runs the AI health analysis of a Project's Flags.</summary>
    /// <remarks>
    /// Analyses every non-archived Flag of the Project with its config in every Environment, and returns one
    /// assessment per Flag, identified by Flag Key. Analytical only: no Flag is changed. A Project with no
    /// Flags gets no assessments, without calling the AI.
    /// </remarks>
    /// <param name="project">The Project key.</param>
    /// <param name="request">Analysis options, including the staleness threshold.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The health analysis.</response>
    /// <response code="400">Validation failed, or the Project key in the route is malformed.</response>
    /// <response code="404">No Project has this key.</response>
    /// <response code="503">The AI analysis is unavailable. Retry after a short delay.</response>
    [HttpPost]
    [ProducesResponseType<ProjectHealthAnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status503ServiceUnavailable,
        "application/problem+json"
    )]
    public async Task<IActionResult> AnalyzeAsync(
        string project,
        [FromBody] ProjectHealthAnalysisRequest request,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);

        ValidationResult validation = await _validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        return Ok(await _service.AnalyzeAsync(project, request, ct));
    }
}
