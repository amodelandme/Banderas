using Banderas.Domain.Enums;
using Banderas.Evaluation;

namespace Banderas.Application.Telemetry;

public interface ITelemetryService
{
    /// <summary>An evaluation on the old <c>/api/evaluate</c> route. Removed with it in #94.</summary>
    void TrackEvaluation(
        string flagName,
        bool result,
        RolloutStrategy strategy,
        EnvironmentType environment
    );

    /// <summary>
    /// An evaluation by the shared engine. Records no user data: the user ID appears only, hashed, in logs.
    /// </summary>
    /// <param name="projectKey">The Project key.</param>
    /// <param name="environmentKey">The Environment key.</param>
    /// <param name="flagKey">The Flag Key that was evaluated.</param>
    /// <param name="reason">The Evaluation Detail's Reason.</param>
    /// <param name="variationKey">The Variation served, or <see langword="null"/> on Reason Error.</param>
    /// <param name="errorCode">The error code, set only on Reason Error.</param>
    void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        string flagKey,
        EvaluationReason reason,
        string? variationKey,
        EvaluationErrorCode? errorCode
    );
}
