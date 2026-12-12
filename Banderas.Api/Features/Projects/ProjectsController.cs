using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Infrastructure.Http;
using Banderas.Api.Shared;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Features.Projects;

/// <summary>Projects and their Environments (Phase 2, ADR-0002).</summary>
[ApiController]
[Authorize(Policy = AuthPolicies.AtLeastViewer)]
[Route("api/v1/projects")]
public sealed class ProjectsController : ControllerBase
{
    private readonly ProjectService _service;
    private readonly IValidator<CreateProjectRequest> _createProjectValidator;
    private readonly IValidator<CreateEnvironmentRequest> _createEnvironmentValidator;

    public ProjectsController(
        ProjectService service,
        IValidator<CreateProjectRequest> createProjectValidator,
        IValidator<CreateEnvironmentRequest> createEnvironmentValidator
    )
    {
        _service = service;
        _createProjectValidator = createProjectValidator;
        _createEnvironmentValidator = createEnvironmentValidator;
    }

    /// <summary>Creates a Project.</summary>
    /// <param name="request">The Project's permanent key and display Name.</param>
    /// <param name="caller">The signed-in person, from their JWT (ADR-0012).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="201">The Project was created.</response>
    /// <response code="400">Validation failed. See the errors collection.</response>
    /// <response code="409">A Project with this key already exists.</response>
    [HttpPost]
    [Authorize(Policy = AuthPolicies.Admin)]
    [ProducesResponseType<ProjectResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status409Conflict,
        "application/problem+json"
    )]
    public async Task<IActionResult> CreateProjectAsync(
        [FromBody] CreateProjectRequest request,
        Caller caller,
        CancellationToken ct
    )
    {
        ValidationResult validation = await _createProjectValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        ProjectResponse created = await _service.CreateProjectAsync(request, caller, ct);
        return CreatedAtRoute(nameof(GetProjectAsync), new { project = created.Key }, created);
    }

    /// <summary>Lists every Project, ordered by key.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The Projects.</response>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProjectResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProjectsAsync(CancellationToken ct) =>
        Ok(await _service.GetProjectsAsync(ct));

    /// <summary>Gets one Project by key.</summary>
    /// <param name="project">The Project key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The Project.</response>
    /// <response code="400">The Project key in the route is malformed.</response>
    /// <response code="404">No Project has this key.</response>
    [HttpGet("{project}", Name = nameof(GetProjectAsync))]
    [ProducesResponseType<ProjectResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> GetProjectAsync(string project, CancellationToken ct)
    {
        RouteParameterGuard.ValidateProjectKey(project);
        return Ok(await _service.GetProjectAsync(project, ct));
    }

    /// <summary>Creates an Environment in a Project.</summary>
    /// <param name="project">The Project key.</param>
    /// <param name="request">The Environment's permanent key, display Name and production marker.</param>
    /// <param name="caller">The signed-in person, from their JWT (ADR-0012).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="201">The Environment was created.</response>
    /// <response code="400">Validation failed, or the Project key in the route is malformed.</response>
    /// <response code="404">No Project has this key.</response>
    /// <response code="409">The Project already has an Environment with this key.</response>
    [HttpPost("{project}/environments")]
    [Authorize(Policy = AuthPolicies.Admin)]
    [ProducesResponseType<EnvironmentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status409Conflict,
        "application/problem+json"
    )]
    public async Task<IActionResult> CreateEnvironmentAsync(
        string project,
        [FromBody] CreateEnvironmentRequest request,
        Caller caller,
        CancellationToken ct
    )
    {
        RouteParameterGuard.ValidateProjectKey(project);

        ValidationResult validation = await _createEnvironmentValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validation.ToDictionary()));
        }

        EnvironmentResponse created = await _service.CreateEnvironmentAsync(
            project,
            request,
            caller,
            ct
        );
        return CreatedAtRoute(nameof(GetEnvironmentsAsync), new { project }, created);
    }

    /// <summary>Lists a Project's Environments, in the order they were created.</summary>
    /// <param name="project">The Project key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The Environments.</response>
    /// <response code="400">The Project key in the route is malformed.</response>
    /// <response code="404">No Project has this key.</response>
    [HttpGet("{project}/environments", Name = nameof(GetEnvironmentsAsync))]
    [ProducesResponseType<IReadOnlyList<EnvironmentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status400BadRequest,
        "application/problem+json"
    )]
    [ProducesResponseType<ProblemDetails>(
        StatusCodes.Status404NotFound,
        "application/problem+json"
    )]
    public async Task<IActionResult> GetEnvironmentsAsync(string project, CancellationToken ct)
    {
        RouteParameterGuard.ValidateProjectKey(project);
        return Ok(await _service.GetEnvironmentsAsync(project, ct));
    }
}
