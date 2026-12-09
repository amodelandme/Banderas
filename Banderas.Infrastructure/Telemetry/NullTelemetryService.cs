using Banderas.Application.Telemetry;
using Banderas.Domain.Enums;
using Banderas.Evaluation;

namespace Banderas.Infrastructure.Telemetry;

public sealed class NullTelemetryService : ITelemetryService
{
    public void TrackEvaluation(
        string flagName,
        bool result,
        RolloutStrategy strategy,
        EnvironmentType environment
    ) { }

    public void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        string flagKey,
        EvaluationReason reason,
        string? variationKey,
        EvaluationErrorCode? errorCode
    ) { }
}
