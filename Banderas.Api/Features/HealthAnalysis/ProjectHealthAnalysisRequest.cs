using System.Text.Json.Serialization;

namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>Options for the AI health analysis of one Project.</summary>
/// <param name="StalenessThresholdDays">
/// Days without a definition change before a Flag counts as stale: 1–365. Absent means 30.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProjectHealthAnalysisRequest(int? StalenessThresholdDays = null);
