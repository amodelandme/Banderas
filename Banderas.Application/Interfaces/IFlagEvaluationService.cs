using Banderas.Application.DTOs;
using Banderas.Evaluation;

namespace Banderas.Application.Interfaces;

/// <summary>
/// Evaluates Flags with the shared engine (ADR-0005): builds the Environment's Ruleset from the stored
/// configs and calls <see cref="Evaluator"/>, so the server and the SDK share one implementation.
/// Takes the engine's context type; no domain type crosses this boundary.
/// </summary>
public interface IFlagEvaluationService
{
    /// <summary>
    /// Evaluates one Flag in one Environment. The context reaches the engine unchanged: the request
    /// validator has already rejected values that cleaning would change.
    /// </summary>
    /// <returns>
    /// The Evaluation Detail for every engine result, including Reason Error. An unknown or archived Flag
    /// Key gives Reason Error with error code <see cref="EvaluationErrorCode.FlagNotFound"/>.
    /// </returns>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    Task<FlagEvaluationResponse> EvaluateAsync(
        string projectKey,
        string environmentKey,
        string flagKey,
        EvaluationContext context,
        CancellationToken ct = default
    );
}
