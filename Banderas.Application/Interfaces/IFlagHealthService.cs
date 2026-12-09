using Banderas.Application.DTOs;

namespace Banderas.Application.Interfaces;

/// <summary>
/// The AI health analysis for one Project. Analytical only: it never changes a Flag (ADR-0009).
/// Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public interface IFlagHealthService
{
    /// <summary>
    /// Analyses the Project's non-archived Flags, each with its config in every Environment. Every
    /// operator-written field goes through the prompt sanitizer before it reaches the model. The request has
    /// passed its validator.
    /// </summary>
    /// <returns>One assessment per Flag, identified by Flag Key. A Project with no Flags gets none.</returns>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Exceptions.AiAnalysisUnavailableException">The AI analysis is unavailable.</exception>
    Task<ProjectHealthAnalysisResponse> AnalyzeAsync(
        string projectKey,
        ProjectHealthAnalysisRequest request,
        CancellationToken ct = default
    );
}
