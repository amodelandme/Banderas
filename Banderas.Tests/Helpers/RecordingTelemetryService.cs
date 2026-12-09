using System.Collections.Concurrent;
using Banderas.Application.Telemetry;
using Banderas.Domain.Enums;
using Banderas.Evaluation;

namespace Banderas.Tests.Helpers;

/// <summary>
/// The one test double for <see cref="ITelemetryService"/>: records every call so a test can assert on it,
/// and does nothing else. The integration project compiles it as a linked file.
/// </summary>
internal sealed class RecordingTelemetryService : ITelemetryService
{
    public RolloutStrategy? LastStrategy { get; private set; }

    public ConcurrentQueue<(
        string Project,
        string Environment,
        EvaluationDetail Detail
    )> FlagEvaluations { get; } = new();

    public void TrackEvaluation(
        string flagName,
        bool result,
        RolloutStrategy strategy,
        EnvironmentType environment
    ) => LastStrategy = strategy;

    public void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        EvaluationDetail detail
    ) => FlagEvaluations.Enqueue((projectKey, environmentKey, detail));
}
