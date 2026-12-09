using Banderas.Application.AI;
using Banderas.Application.DTOs;
using Banderas.Application.Evaluation;
using Banderas.Application.Services;
using Banderas.Application.Strategies;
using Banderas.Application.Telemetry;
using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Banderas.Tests.Services;

[Trait("Category", "Unit")]
public sealed class BanderasServiceLoggingTests
{
    private readonly TestBanderasRepository _repo;
    private readonly FeatureEvaluator _evaluator;
    private readonly FakeLogger<BanderasService> _fakeLogger;
    private readonly RecordingTelemetryService _telemetry = new();
    private readonly BanderasService _service;

    public BanderasServiceLoggingTests()
    {
        _repo = new TestBanderasRepository();
        _evaluator = new FeatureEvaluator(new IRolloutStrategy[] { new NoneStrategy() });
        _fakeLogger = new FakeLogger<BanderasService>();
        StrategyConfigFactory configFactory = new([
            new NoneConfigValidator(),
            new PercentageConfigValidator(),
            new RoleBasedConfigValidator(),
        ]);
        _service = new BanderasService(
            _repo,
            _evaluator,
            _fakeLogger,
            _telemetry,
            new NullPromptSanitizer(),
            new NullAiFlagAnalyzer(),
            configFactory
        );
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task IsEnabledAsync_DisabledFlag_LogsFlagDisabledReasonAsync()
    {
        _repo.FlagToReturn = new Flag(
            "my-flag",
            EnvironmentType.Development,
            isEnabled: false,
            RolloutStrategy.None,
            new StrategyConfig(RolloutStrategy.None, "{}"),
            variations: FlagBuilder.DefaultVariations()
        );

        FeatureEvaluationContext context = new("user-1", [], EnvironmentType.Development);

        bool isEnabled = await _service.IsEnabledAsync("my-flag", context);

        FakeLogRecord record = _fakeLogger.LatestRecord;

        Assert.False(isEnabled);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Equal("FlagDisabled", record.GetStructuredStateValue("Reason")?.ToString());
        Assert.Null(record.GetStructuredStateValue("StrategyType"));
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task IsEnabledAsync_DisabledFlag_TracksTheFlagsConfiguredStrategyAsync()
    {
        _repo.FlagToReturn = FlagBuilder.Build(
            name: "my-flag",
            isEnabled: false,
            strategy: RolloutStrategy.Percentage,
            strategyConfig: "{\"percentage\":50}"
        );

        FeatureEvaluationContext context = new("user-1", [], EnvironmentType.Development);

        await _service.IsEnabledAsync("my-flag", context);

        Assert.Equal(RolloutStrategy.Percentage, _telemetry.LastStrategy);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task IsEnabledAsync_EnabledFlag_LogsStrategyEvaluatedReasonAsync()
    {
        _repo.FlagToReturn = new Flag(
            "my-flag",
            EnvironmentType.Development,
            isEnabled: true,
            RolloutStrategy.None,
            new StrategyConfig(RolloutStrategy.None, "{}"),
            variations: FlagBuilder.DefaultVariations()
        );

        FeatureEvaluationContext context = new("user-1", [], EnvironmentType.Development);

        bool isEnabled = await _service.IsEnabledAsync("my-flag", context);

        FakeLogRecord record = _fakeLogger.LatestRecord;

        Assert.True(isEnabled);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Equal("StrategyEvaluated", record.GetStructuredStateValue("Reason")?.ToString());
        Assert.Equal("None", record.GetStructuredStateValue("StrategyType")?.ToString());
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task IsEnabledAsync_AnyOutcome_LogsHashedUserIdNotRawAsync()
    {
        _repo.FlagToReturn = new Flag(
            "my-flag",
            EnvironmentType.Development,
            isEnabled: false,
            RolloutStrategy.None,
            new StrategyConfig(RolloutStrategy.None, "{}"),
            variations: FlagBuilder.DefaultVariations()
        );

        const string RawUserId = "user-abc-123";
        FeatureEvaluationContext context = new(RawUserId, [], EnvironmentType.Development);

        await _service.IsEnabledAsync("my-flag", context);

        FakeLogRecord record = _fakeLogger.LatestRecord;
        string? loggedUserId = record.GetStructuredStateValue("UserId")?.ToString();

        Assert.NotNull(loggedUserId);
        Assert.DoesNotContain(RawUserId, record.Message);
        Assert.NotEqual(RawUserId, loggedUserId);
        Assert.Matches("^[0-9a-f]{8}$", loggedUserId);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public async Task IsEnabledAsync_FlagNotFound_LogsWarningBeforeExceptionAsync()
    {
        _repo.FlagToReturn = null;

        FeatureEvaluationContext context = new("user-1", [], EnvironmentType.Development);

        await Assert.ThrowsAsync<FlagNotFoundException>(() =>
            _service.IsEnabledAsync("missing-flag", context)
        );

        FakeLogRecord record = _fakeLogger.LatestRecord;

        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("missing-flag", record.Message);
    }

    private sealed class RecordingTelemetryService : ITelemetryService
    {
        public RolloutStrategy? LastStrategy { get; private set; }

        public void TrackEvaluation(
            string flagName,
            bool result,
            RolloutStrategy strategy,
            EnvironmentType environment
        ) => LastStrategy = strategy;

        public void TrackFlagEvaluation(
            string projectKey,
            string environmentKey,
            string flagKey,
            Banderas.Evaluation.EvaluationReason reason,
            string? variationKey,
            Banderas.Evaluation.EvaluationErrorCode? errorCode
        ) { }
    }

    private sealed class NullPromptSanitizer : IPromptSanitizer
    {
        public string Sanitize(string input) => input;
    }

    private sealed class NullAiFlagAnalyzer : IAiFlagAnalyzer
    {
        public Task<FlagHealthAnalysisResponse> AnalyzeAsync(
            IReadOnlyList<FlagResponse> flags,
            int stalenessThresholdDays,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    private sealed class TestBanderasRepository : IBanderasRepository
    {
        public Flag? FlagToReturn { get; set; }

        public Task<Flag?> GetByNameReadOnlyAsync(
            string name,
            EnvironmentType environment,
            CancellationToken ct = default
        ) => Task.FromResult(FlagToReturn);

        public Task<Flag?> GetByNameForUpdateAsync(
            string name,
            EnvironmentType environment,
            CancellationToken ct = default
        ) => Task.FromResult(FlagToReturn);

        public Task<bool> ExistsAsync(
            string name,
            EnvironmentType environment,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<Flag>> GetAllAsync(
            EnvironmentType? environment = null,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public Task AddAsync(Flag flag, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
