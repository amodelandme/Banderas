using Banderas.Application.Telemetry;
using Banderas.Evaluation;

namespace Banderas.Infrastructure.Telemetry;

public sealed class NullTelemetryService : ITelemetryService
{
    public void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        EvaluationDetail detail
    ) { }
}
