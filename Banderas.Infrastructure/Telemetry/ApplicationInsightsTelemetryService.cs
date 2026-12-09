using Banderas.Application.Telemetry;
using Banderas.Domain.Enums;
using Banderas.Evaluation;
using Microsoft.ApplicationInsights;

namespace Banderas.Infrastructure.Telemetry;

public sealed class ApplicationInsightsTelemetryService : ITelemetryService
{
    private readonly TelemetryClient _telemetryClient;

    public ApplicationInsightsTelemetryService(TelemetryClient telemetryClient)
    {
        _telemetryClient = telemetryClient;
    }

    public void TrackEvaluation(
        string flagName,
        bool result,
        RolloutStrategy strategy,
        EnvironmentType environment
    )
    {
        var properties = new Dictionary<string, string>
        {
            ["FlagName"] = flagName,
            ["Result"] = result ? "enabled" : "disabled",
            ["Strategy"] = strategy.ToString(),
            ["Environment"] = environment.ToString(),
        };

        _telemetryClient.TrackEvent("flag.evaluated", properties);
    }

    public void TrackFlagEvaluation(
        string projectKey,
        string environmentKey,
        string flagKey,
        EvaluationReason reason,
        string? variationKey,
        EvaluationErrorCode? errorCode
    )
    {
        var properties = new Dictionary<string, string>
        {
            ["ProjectKey"] = projectKey,
            ["EnvironmentKey"] = environmentKey,
            ["FlagKey"] = flagKey,
            ["Reason"] = reason.ToString(),
        };

        // Absent rather than empty when there is nothing to report, so queries can test for presence.
        if (variationKey is not null)
        {
            properties["VariationKey"] = variationKey;
        }

        if (errorCode is not null)
        {
            properties["ErrorCode"] = errorCode.Value.ToString();
        }

        _telemetryClient.TrackEvent("flag.evaluated.v1", properties);
    }
}
