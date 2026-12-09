using Banderas.Evaluation;

namespace Banderas.Api.Features.RemoteEvaluation;

public interface ITelemetryService
{
    /// <summary>
    /// An evaluation by the shared engine: records the Flag Key, Reason, Variation key and error code from
    /// <paramref name="detail"/>. Records no user data: the user ID appears only, hashed, in logs.
    /// </summary>
    /// <param name="projectKey">The Project key.</param>
    /// <param name="environmentKey">The Environment key.</param>
    /// <param name="detail">The engine's Evaluation Detail.</param>
    void TrackFlagEvaluation(string projectKey, string environmentKey, EvaluationDetail detail);
}
