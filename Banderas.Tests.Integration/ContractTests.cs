using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Domain.Enums;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration;

/// <summary>
/// Pins the JSON wire shape of every API response.
/// These tests parse raw JsonDocument — not typed deserialization — so that field renames,
/// casing changes, and enum-format changes are caught before they break SDK consumers.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ContractTests : IntegrationTestBase
{
    public ContractTests(BanderasApiFactory factory)
        : base(factory) { }

    // -------------------------------------------------------------------------
    // AC-1: FlagResponse shape — POST create
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateFlag_ResponseShape_ContainsAllExpectedFieldsAsync()
    {
        // Arrange
        var payload = new
        {
            Name = "contract-create-flag",
            Environment = EnvironmentType.Development,
            IsEnabled = true,
            StrategyType = RolloutStrategy.None,
            StrategyConfig = (string?)null,
            Variations = new[]
            {
                new
                {
                    Key = "off",
                    Kind = "Boolean",
                    Value = "false",
                },
                new
                {
                    Key = "on",
                    Kind = "Boolean",
                    Value = "true",
                },
            },
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags",
            payload,
            JsonOptions
        );

        // Assert — status
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        // Assert — wire shape
        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;

        AssertFlagResponseShape(root);
        AssertVariationsShape(root);

        // description must be present and null (not absent)
        root.TryGetProperty("description", out JsonElement description)
            .ShouldBeTrue("FlagResponse must always include 'description'");
        description.ValueKind.ShouldBe(JsonValueKind.Null);

        // tags must be present and empty array (not absent)
        root.TryGetProperty("tags", out JsonElement tags)
            .ShouldBeTrue("FlagResponse must always include 'tags'");
        tags.ValueKind.ShouldBe(JsonValueKind.Array);
        tags.GetArrayLength().ShouldBe(0);
    }

    // -------------------------------------------------------------------------
    // AC-2: FlagResponse shape — GET single
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFlagByName_ResponseShape_ContainsAllExpectedFieldsAsync()
    {
        // Arrange
        await CreateFlagAsync("contract-get-flag");

        // Act
        HttpResponseMessage response = await Client.GetAsync(
            "/api/flags/contract-get-flag?environment=Development"
        );

        // Assert — status and content-type
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        // Assert — wire shape
        using JsonDocument doc = await ReadRawJsonAsync(response);
        AssertFlagResponseShape(doc.RootElement);
        AssertOptionalMetadataFields(doc.RootElement);
        AssertVariationsShape(doc.RootElement);
    }

    // -------------------------------------------------------------------------
    // AC-3: FlagResponse[] shape — GET all
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetAllFlags_ResponseShape_IsArrayWithCorrectElementShapeAsync()
    {
        // Arrange
        await CreateFlagAsync("contract-list-flag");

        // Act
        HttpResponseMessage response = await Client.GetAsync("/api/flags?environment=Development");

        // Assert — status and content-type
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        // Assert — wire shape
        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;
        root.ValueKind.ShouldBe(JsonValueKind.Array);
        root.GetArrayLength().ShouldBeGreaterThan(0);

        JsonElement firstElement = root[0];
        AssertFlagResponseShape(firstElement);
        AssertOptionalMetadataFields(firstElement);
        AssertVariationsShape(firstElement);
    }

    // -------------------------------------------------------------------------
    // AC-12: Variations wire shape across every success response
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task CreateFlag_ResponseShape_IncludesVariationsArrayAsync()
    {
        var payload = new
        {
            Name = "contract-variations-create",
            Environment = EnvironmentType.Development,
            IsEnabled = true,
            StrategyType = RolloutStrategy.None,
            StrategyConfig = (string?)null,
            Variations = new[]
            {
                new
                {
                    Key = "low",
                    Kind = "Number",
                    Value = "0",
                },
                new
                {
                    Key = "mid",
                    Kind = "Number",
                    Value = "50",
                },
            },
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags",
            payload,
            JsonOptions
        );
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument doc = await ReadRawJsonAsync(response);
        AssertVariationsShape(doc.RootElement);

        // Order preservation: array index reflects input order (DD-3).
        JsonElement variations = doc.RootElement.GetProperty("variations");
        variations[0].GetProperty("key").GetString().ShouldBe("low");
        variations[1].GetProperty("key").GetString().ShouldBe("mid");
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFlag_ResponseShape_IncludesVariationsArrayAsync()
    {
        await CreateFlagAsync("contract-variations-get");

        HttpResponseMessage response = await Client.GetAsync(
            "/api/flags/contract-variations-get?environment=Development"
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument doc = await ReadRawJsonAsync(response);
        AssertVariationsShape(doc.RootElement);
    }

    // -------------------------------------------------------------------------
    // AC-4: EvaluationResponse shape
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_ResponseShape_ContainsIsEnabledAsBooleanAsync()
    {
        // Arrange
        await CreateFlagAsync("contract-eval-flag");
        var request = new
        {
            FlagName = "contract-eval-flag",
            UserId = "user-contract",
            UserRoles = Array.Empty<string>(),
            Environment = EnvironmentType.Development,
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert — status and content-type
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        // Assert — wire shape
        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;

        root.TryGetProperty("isEnabled", out JsonElement isEnabled)
            .ShouldBeTrue("EvaluationResponse must contain 'isEnabled'");
        isEnabled.ValueKind.ShouldBeOneOf(
            [JsonValueKind.True, JsonValueKind.False],
            "isEnabled must be a JSON boolean"
        );
    }

    // -------------------------------------------------------------------------
    // AC-5: FlagHealthAnalysisResponse shape
    // -------------------------------------------------------------------------

    [Fact]
    [Trait("Category", "Integration")]
    public async Task AnalyzeFlags_ResponseShape_ContainsAllExpectedFieldsAsync()
    {
        // Arrange
        await CreateFlagAsync("contract-health-flag");
        var request = new { StalenessThresholdDays = (int?)null };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags/health",
            request,
            JsonOptions
        );

        // Assert — status and content-type
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        // Assert — top-level wire shape
        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;

        root.TryGetProperty("summary", out JsonElement summary)
            .ShouldBeTrue("FlagHealthAnalysisResponse must contain 'summary'");
        summary.ValueKind.ShouldBe(JsonValueKind.String);

        root.TryGetProperty("flags", out JsonElement flags)
            .ShouldBeTrue("FlagHealthAnalysisResponse must contain 'flags'");
        flags.ValueKind.ShouldBe(JsonValueKind.Array);

        root.TryGetProperty("analyzedAt", out JsonElement analyzedAt)
            .ShouldBeTrue("FlagHealthAnalysisResponse must contain 'analyzedAt'");
        analyzedAt.ValueKind.ShouldBe(JsonValueKind.String);

        root.TryGetProperty("stalenessThresholdDays", out JsonElement stalenessThresholdDays)
            .ShouldBeTrue("FlagHealthAnalysisResponse must contain 'stalenessThresholdDays'");
        stalenessThresholdDays.ValueKind.ShouldBe(JsonValueKind.Number);

        // Assert — nested FlagAssessment shape (at least one flag)
        flags.GetArrayLength().ShouldBeGreaterThan(0);
        JsonElement assessment = flags[0];

        assessment
            .TryGetProperty("name", out JsonElement assessmentName)
            .ShouldBeTrue("FlagAssessment must contain 'name'");
        assessmentName.ValueKind.ShouldBe(JsonValueKind.String);

        assessment
            .TryGetProperty("status", out JsonElement assessmentStatus)
            .ShouldBeTrue("FlagAssessment must contain 'status'");
        assessmentStatus.ValueKind.ShouldBe(JsonValueKind.String);

        assessment
            .TryGetProperty("reason", out JsonElement assessmentReason)
            .ShouldBeTrue("FlagAssessment must contain 'reason'");
        assessmentReason.ValueKind.ShouldBe(JsonValueKind.String);

        assessment
            .TryGetProperty("recommendation", out JsonElement assessmentRecommendation)
            .ShouldBeTrue("FlagAssessment must contain 'recommendation'");
        assessmentRecommendation.ValueKind.ShouldBe(JsonValueKind.String);
    }

    // -------------------------------------------------------------------------
    // Shared helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Asserts the 9 positional fields present on every FlagResponse.
    /// Enum fields (environment, strategyType) are asserted as strings — not integers.
    /// </summary>
    private static void AssertFlagResponseShape(JsonElement element)
    {
        element
            .TryGetProperty("id", out JsonElement id)
            .ShouldBeTrue("FlagResponse must contain 'id'");
        id.ValueKind.ShouldBe(JsonValueKind.String);

        element
            .TryGetProperty("name", out JsonElement name)
            .ShouldBeTrue("FlagResponse must contain 'name'");
        name.ValueKind.ShouldBe(JsonValueKind.String);

        element
            .TryGetProperty("environment", out JsonElement environment)
            .ShouldBeTrue("FlagResponse must contain 'environment'");
        environment.ValueKind.ShouldBe(
            JsonValueKind.String,
            "EnvironmentType must serialize as a string, not an integer"
        );

        element
            .TryGetProperty("isEnabled", out JsonElement isEnabled)
            .ShouldBeTrue("FlagResponse must contain 'isEnabled'");
        isEnabled.ValueKind.ShouldBeOneOf(
            [JsonValueKind.True, JsonValueKind.False],
            "isEnabled must be a boolean"
        );

        element
            .TryGetProperty("isArchived", out JsonElement isArchived)
            .ShouldBeTrue("FlagResponse must contain 'isArchived'");
        isArchived.ValueKind.ShouldBeOneOf(
            [JsonValueKind.True, JsonValueKind.False],
            "isArchived must be a boolean"
        );

        element
            .TryGetProperty("strategyType", out JsonElement strategyType)
            .ShouldBeTrue("FlagResponse must contain 'strategyType'");
        strategyType.ValueKind.ShouldBe(
            JsonValueKind.String,
            "RolloutStrategy must serialize as a string, not an integer"
        );

        element
            .TryGetProperty("strategyConfig", out _)
            .ShouldBeTrue("FlagResponse must contain 'strategyConfig'");

        element
            .TryGetProperty("createdAt", out JsonElement createdAt)
            .ShouldBeTrue("FlagResponse must contain 'createdAt'");
        createdAt.ValueKind.ShouldBe(JsonValueKind.String);

        element
            .TryGetProperty("updatedAt", out JsonElement updatedAt)
            .ShouldBeTrue("FlagResponse must contain 'updatedAt'");
        updatedAt.ValueKind.ShouldBe(JsonValueKind.String);
    }

    /// <summary>
    /// Asserts the 2 init-only optional metadata fields are always present in the JSON,
    /// even when their values are null / empty array.
    /// </summary>
    private static void AssertOptionalMetadataFields(JsonElement element)
    {
        element
            .TryGetProperty("description", out _)
            .ShouldBeTrue("FlagResponse must always include 'description' (even when null)");

        element
            .TryGetProperty("tags", out JsonElement tags)
            .ShouldBeTrue("FlagResponse must always include 'tags' (even when empty)");
        tags.ValueKind.ShouldBe(JsonValueKind.Array);
    }

    /// <summary>
    /// Asserts the variations wire contract: present, non-empty, ordered array of
    /// objects with camelCase <c>key</c> / <c>kind</c> / <c>value</c> fields, where
    /// <c>kind</c> is the enum name (a string, not an integer).
    /// </summary>
    private static void AssertVariationsShape(JsonElement element)
    {
        element
            .TryGetProperty("variations", out JsonElement variations)
            .ShouldBeTrue("FlagResponse must always include 'variations'");
        variations.ValueKind.ShouldBe(JsonValueKind.Array);
        variations.GetArrayLength().ShouldBeGreaterThan(0, "variations is never empty");

        foreach (JsonElement variation in variations.EnumerateArray())
        {
            variation
                .TryGetProperty("key", out JsonElement key)
                .ShouldBeTrue("each variation must contain 'key'");
            key.ValueKind.ShouldBe(JsonValueKind.String);

            variation
                .TryGetProperty("kind", out JsonElement kind)
                .ShouldBeTrue("each variation must contain 'kind'");
            kind.ValueKind.ShouldBe(
                JsonValueKind.String,
                "VariationKind must serialize as a string, not an integer"
            );

            variation
                .TryGetProperty("value", out JsonElement value)
                .ShouldBeTrue("each variation must contain 'value'");
            value.ValueKind.ShouldBe(JsonValueKind.String);
        }
    }

    private async Task<bool> CreateFlagAsync(string name)
    {
        var payload = new
        {
            Name = name,
            Environment = EnvironmentType.Development,
            IsEnabled = true,
            StrategyType = RolloutStrategy.None,
            StrategyConfig = (string?)null,
            Variations = new[]
            {
                new
                {
                    Key = "off",
                    Kind = "Boolean",
                    Value = "false",
                },
                new
                {
                    Key = "on",
                    Kind = "Boolean",
                    Value = "true",
                },
            },
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags",
            payload,
            JsonOptions
        );
        return response.StatusCode == HttpStatusCode.Created;
    }
}
