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
        EvaluationDetail detail
    )
    {
        var properties = new Dictionary<string, string>
        {
            ["ProjectKey"] = projectKey,
            ["EnvironmentKey"] = environmentKey,
            ["FlagKey"] = detail.FlagKey,
            ["Reason"] = detail.Reason.ToString(),
        };

        // Absent rather than empty when there is nothing to report, so queries can test for presence.
        if (detail.VariationKey is not null)
        {
            properties["VariationKey"] = detail.VariationKey;
        }

        if (detail.ErrorCode is not null)
        {
            properties["ErrorCode"] = detail.ErrorCode.Value.ToString();
        }

        _telemetryClient.TrackEvent("flag.evaluated.v1", properties);
    }
}
