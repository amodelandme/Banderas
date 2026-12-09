using Banderas.Evaluation;

namespace Banderas.Api.Features.RemoteEvaluation;

public sealed class NullTelemetryService : ITelemetryService
{
    public void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        EvaluationDetail detail
    ) { }
}
