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
    /// An evaluation by the shared engine: records the Flag Key, Reason, Variation key and error code from
    /// <paramref name="detail"/>. Records no user data: the user ID appears only, hashed, in logs.
    /// </summary>
    /// <param name="projectKey">The Project key.</param>
    /// <param name="environmentKey">The Environment key.</param>
    /// <param name="detail">The engine's Evaluation Detail.</param>
    void TrackFlagEvaluation(string projectKey, string environmentKey, EvaluationDetail detail);
}
