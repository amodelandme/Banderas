namespace Banderas.Api.Features.HealthAnalysis;

public sealed class UnavailableAiFlagAnalyzer : IAiFlagAnalyzer
{
    private readonly string _message;

    public UnavailableAiFlagAnalyzer(string message)
    {
        _message = message;
    }

    public Task<ProjectHealthAnalysisResponse> AnalyzeProjectAsync(
        IReadOnlyList<FlagHealthInput> flags,
        int stalenessThresholdDays,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromException<ProjectHealthAnalysisResponse>(
            new AiAnalysisUnavailableException(_message)
        );
}
