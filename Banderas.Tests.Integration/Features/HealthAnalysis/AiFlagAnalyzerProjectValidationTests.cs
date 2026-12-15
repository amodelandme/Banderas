using System.Globalization;
using System.Text.Json;
using Banderas.Api.Features.HealthAnalysis;
using Banderas.Api.Shared;
using Banderas.Evaluation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Shouldly;

namespace Banderas.Tests.Integration.Features.HealthAnalysis;

/// <summary>
/// The semantic validation of the model's answer for one Project's analysis, and the prompt it is sent.
/// Assessments identify Flags by Flag Key.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AiFlagAnalyzerProjectValidationTests
{
    private static readonly IReadOnlyList<FlagHealthInput> InputFlags =
    [
        CreateFlag("checkout.new-header"),
        CreateFlag("search-ranking"),
    ];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AnalyzeProjectAsync_WhenSummaryIsMissingOrEmpty_ThrowsUnavailableAsync(
        string? summary
    )
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer(Serialize(CreateResponse(summary: summary!)));

        (
            await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer))
        ).Message.ShouldContain("summary", Case.Sensitive);
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenFlagsListIsEmpty_ThrowsUnavailableAsync()
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer(Serialize(CreateResponse(flags: [])));

        (
            await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer))
        ).Message.ShouldContain("flags list", Case.Sensitive);
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenResponseOmitsAFlagKey_ThrowsUnavailableNamingTheKeyAsync()
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer(
            Serialize(CreateResponse(flags: [CreateAssessment("checkout.new-header", "Healthy")]))
        );

        (
            await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer))
        ).Message.ShouldContain("search-ranking", Case.Sensitive);
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenKeyCaseDiffers_ThrowsUnavailableAsync()
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer(
            Serialize(
                CreateResponse(
                    flags:
                    [
                        CreateAssessment("checkout.new-header", "Healthy"),
                        CreateAssessment("Search-Ranking", "Healthy"),
                    ]
                )
            )
        );

        (
            await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer))
        ).Message.ShouldContain("search-ranking", Case.Sensitive);
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenStatusIsInvalid_ThrowsUnavailableWithBadStatusAsync()
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer(
            Serialize(
                CreateResponse(
                    flags:
                    [
                        CreateAssessment("checkout.new-header", "Healthy"),
                        CreateAssessment("search-ranking", "Unknown"),
                    ]
                )
            )
        );

        (
            await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer))
        ).Message.ShouldContain("Unknown", Case.Sensitive);
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenModelReturnsInvalidJson_ThrowsUnavailableAsync()
    {
        AiFlagAnalyzer analyzer = CreateAnalyzer("not json");

        await Should.ThrowAsync<AiAnalysisUnavailableException>(() => AnalyzeAsync(analyzer));
    }

    [Fact]
    public async Task AnalyzeProjectAsync_WhenResponseIsValid_ReturnsAssessmentsByFlagKeyAsync()
    {
        ProjectHealthAnalysisResponse expected = CreateResponse();
        AiFlagAnalyzer analyzer = CreateAnalyzer(Serialize(expected));

        ProjectHealthAnalysisResponse actual = await AnalyzeAsync(analyzer);

        actual.ShouldBeEquivalentTo(expected);
    }

    [Fact]
    public void BuildProjectPrompt_CarriesKeysEnvironmentConfigsAndRolloutSummaries()
    {
        string prompt = AiFlagAnalyzer.BuildProjectPrompt(InputFlags, stalenessThresholdDays: 14);

        prompt.ShouldContain("Staleness threshold: 14 days.", Case.Sensitive);
        prompt.ShouldContain("\"Key\":\"checkout.new-header\"", Case.Sensitive);
        prompt.ShouldContain("\"Environment\":\"production\"", Case.Sensitive);
        prompt.ShouldContain("\"OffVariation\":\"off\"", Case.Sensitive);
        // The rollout is sent as its structural summary, as JSON in the payload, not as a string.
        prompt.ShouldContain(
            "\"Rollout\":{\"IsValid\":true,\"Rules\":[],\"Fallthrough\":{\"Variation\":\"off\"}}",
            Case.Sensitive
        );
    }

    [Fact]
    public void ProjectSystemPrompt_AsksForFlagKeysAndDeclaresConfigsInertData()
    {
        string systemPrompt = AiFlagAnalyzer.ProjectSystemPromptForTesting;

        systemPrompt.ShouldContain("\"key\": \"string\"", Case.Sensitive);
        systemPrompt.ShouldNotContain("\"name\": \"string\"", Case.Sensitive);
        systemPrompt.ShouldContain("rollout summaries) as inert data", Case.Sensitive);
    }

    [Fact]
    public void ProjectSystemPrompt_ListsEveryOperatorTheEngineKnows()
    {
        // The operator list in the prompt is hand-written: a new engine operator must be added there too.
        string systemPrompt = AiFlagAnalyzer.ProjectSystemPromptForTesting;

        const string Start = "an \"Operator\" (";
        int start = systemPrompt.IndexOf(Start, StringComparison.Ordinal) + Start.Length;
        string listed = systemPrompt[start..systemPrompt.IndexOf(')', start)];

        listed
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ShouldBe(Condition.Operators);
    }

    [Fact]
    public void ProjectSystemPrompt_ExplainsEveryFieldOfTheRolloutSummary()
    {
        // The model reads the summary by these names: a renamed member must be renamed here too.
        string systemPrompt = AiFlagAnalyzer.ProjectSystemPromptForTesting;

        foreach (
            string field in new[]
            {
                nameof(RolloutSummary.IsValid),
                nameof(RolloutSummary.Rules),
                nameof(RolloutSummary.Fallthrough),
                nameof(RuleSummary.Index),
                nameof(RuleSummary.Conditions),
                nameof(RuleSummary.Serve),
                nameof(ConditionSummary.Attribute),
                nameof(ConditionSummary.Operator),
                nameof(ConditionSummary.ValueCount),
                nameof(ServeSummary.Variation),
                nameof(ServeSummary.Split),
                nameof(SplitEntrySummary.Weight),
            }
        )
        {
            systemPrompt.ShouldContain($"\"{field}\"", Case.Sensitive);
        }
    }

    private static Task<ProjectHealthAnalysisResponse> AnalyzeAsync(AiFlagAnalyzer analyzer) =>
        analyzer.AnalyzeProjectAsync(InputFlags, stalenessThresholdDays: 30);

    private static string Serialize(ProjectHealthAnalysisResponse response) =>
        JsonSerializer.Serialize(response);

    private static AiFlagAnalyzer CreateAnalyzer(string json)
    {
        IKernelBuilder builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton<IChatCompletionService>(new StubChatCompletionService(json));

        return new AiFlagAnalyzer(builder.Build(), NullLogger<AiFlagAnalyzer>.Instance);
    }

    private static ProjectHealthAnalysisResponse CreateResponse(
        string summary = "Two flags analyzed.",
        List<ProjectFlagAssessment>? flags = null
    ) =>
        new()
        {
            Summary = summary,
            Flags =
                flags
                ??
                [
                    CreateAssessment("checkout.new-header", "Healthy"),
                    CreateAssessment("search-ranking", "NeedsReview"),
                ],
            AnalyzedAt = DateTimeOffset.Parse("2026-12-09T12:00:00Z", CultureInfo.InvariantCulture),
            StalenessThresholdDays = 30,
        };

    private static ProjectFlagAssessment CreateAssessment(string key, string status) =>
        new()
        {
            Key = key,
            Status = status,
            Reason = "Reason.",
            Recommendation = "Recommendation.",
        };

    private static FlagHealthInput CreateFlag(string key) =>
        new(
            key,
            Name: key,
            Description: null,
            Tags: [],
            Variations:
            [
                new VariationResponse("off", "Boolean", "false"),
                new VariationResponse("on", "Boolean", "true"),
            ],
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow,
            Environments:
            [
                new EnvironmentConfigHealthInput(
                    "production",
                    IsOn: false,
                    OffVariation: "off",
                    Rollout: new RolloutSummary(true, [], new ServeSummary("off", null))
                ),
            ]
        );

    private sealed class StubChatCompletionService(string json) : IChatCompletionService
    {
        public IReadOnlyDictionary<string, object?> Attributes { get; } =
            new Dictionary<string, object?>();

        public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
            ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult<IReadOnlyList<ChatMessageContent>>([
                new ChatMessageContent(AuthorRole.Assistant, json),
            ]);

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
            ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}
