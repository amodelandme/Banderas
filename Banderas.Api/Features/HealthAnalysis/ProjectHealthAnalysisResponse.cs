namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>The AI health analysis of one Project's non-archived Flags.</summary>
public sealed record ProjectHealthAnalysisResponse
{
    /// <summary>One-sentence headline.</summary>
    public required string Summary { get; init; }

    /// <summary>One assessment per non-archived Flag, healthy and unhealthy alike.</summary>
    public required List<ProjectFlagAssessment> Flags { get; init; }

    /// <summary>UTC time the analysis was generated.</summary>
    public required DateTimeOffset AnalyzedAt { get; init; }

    /// <summary>Staleness threshold used for this analysis (days).</summary>
    public required int StalenessThresholdDays { get; init; }
}

/// <summary>The health assessment of one Flag, identified by its Flag Key.</summary>
public sealed record ProjectFlagAssessment
{
    /// <summary>The Flag Key of the assessed Flag.</summary>
    public required string Key { get; init; }

    /// <summary>
    /// Health status assigned by the AI analysis.
    /// One of: <c>Healthy</c>, <c>Stale</c>, <c>Misconfigured</c>, <c>NeedsReview</c>.
    /// </summary>
    public required string Status { get; init; }

    /// <summary>Plain-English explanation of why this status was assigned.</summary>
    public required string Reason { get; init; }

    /// <summary>Actionable recommendation for resolving the identified issue.</summary>
    public required string Recommendation { get; init; }
}
