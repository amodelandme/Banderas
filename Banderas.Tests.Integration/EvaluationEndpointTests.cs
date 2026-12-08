using System.Net;
using System.Net.Http.Json;
using Banderas.Application.DTOs;
using Banderas.Domain.Enums;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration;

[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class EvaluationEndpointTests : IntegrationTestBase
{
    public EvaluationEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_EnabledNoneStrategy_ReturnsTrueAsync()
    {
        // Arrange
        await CreateFlagAsync(name: "enabled-none-flag");
        var request = new EvaluationRequest(
            "enabled-none-flag",
            "user-1",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        EvaluationResponse? body = await response.Content.ReadFromJsonAsync<EvaluationResponse>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_DisabledFlag_ReturnsFalseAsync()
    {
        // Arrange
        await CreateFlagAsync(name: "disabled-flag", isEnabled: false);
        var request = new EvaluationRequest(
            "disabled-flag",
            "user-1",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        EvaluationResponse? body = await response.Content.ReadFromJsonAsync<EvaluationResponse>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_PercentageStrategy_ReturnsDeterministicResultAsync()
    {
        // Arrange
        await CreateFlagAsync(
            name: "percentage-flag",
            strategyType: RolloutStrategy.Percentage,
            strategyConfig: """{"percentage": 50}"""
        );
        var request = new EvaluationRequest(
            "percentage-flag",
            "deterministic-user",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage firstResponse = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );
        HttpResponseMessage secondResponse = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        firstResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        secondResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        EvaluationResponse? firstBody =
            await firstResponse.Content.ReadFromJsonAsync<EvaluationResponse>(JsonOptions);
        EvaluationResponse? secondBody =
            await secondResponse.Content.ReadFromJsonAsync<EvaluationResponse>(JsonOptions);

        firstBody.ShouldNotBeNull();
        secondBody.ShouldNotBeNull();
        firstBody!.IsEnabled.ShouldBe(secondBody!.IsEnabled);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_RoleStrategy_MatchingRole_ReturnsTrueAsync()
    {
        // Arrange
        await CreateFlagAsync(
            name: "role-match-flag",
            strategyType: RolloutStrategy.RoleBased,
            strategyConfig: """{"roles": ["Admin"]}"""
        );
        var request = new EvaluationRequest(
            "role-match-flag",
            "user-1",
            ["Admin"],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        EvaluationResponse? body = await response.Content.ReadFromJsonAsync<EvaluationResponse>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.IsEnabled.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_RoleStrategy_NoMatchingRole_ReturnsFalseAsync()
    {
        // Arrange
        await CreateFlagAsync(
            name: "role-no-match-flag",
            strategyType: RolloutStrategy.RoleBased,
            strategyConfig: """{"roles": ["Admin"]}"""
        );
        var request = new EvaluationRequest(
            "role-no-match-flag",
            "user-1",
            ["Viewer"],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        EvaluationResponse? body = await response.Content.ReadFromJsonAsync<EvaluationResponse>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_FlagNotFound_Returns404Async()
    {
        // Arrange
        var request = new EvaluationRequest(
            "missing-flag",
            "user-1",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ProblemDetails body = await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
        body.Detail.ShouldNotBeNull()
            .ShouldContain("No feature flag with name 'missing-flag' was found.", Case.Sensitive);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_ArchivedFlag_Returns404Async()
    {
        // Arrange
        await CreateFlagAsync(name: "archived-eval-flag");
        HttpResponseMessage archiveResponse = await Client.DeleteAsync(
            "/api/flags/archived-eval-flag?environment=Development"
        );
        archiveResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var request = new EvaluationRequest(
            "archived-eval-flag",
            "user-1",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        ProblemDetails body = await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
        body.Detail.ShouldNotBeNull().ShouldContain("archived-eval-flag", Case.Sensitive);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Evaluate_MissingUserId_Returns400Async()
    {
        // Arrange
        await CreateFlagAsync(name: "missing-user-id-flag");
        var request = new EvaluationRequest(
            "missing-user-id-flag",
            "",
            [],
            EnvironmentType.Development
        );

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/evaluate",
            request,
            JsonOptions
        );

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.ShouldContainKey("UserId");
    }

    private async Task<FlagResponse> CreateFlagAsync(
        string name = "test-flag",
        EnvironmentType environment = EnvironmentType.Development,
        bool isEnabled = true,
        RolloutStrategy strategyType = RolloutStrategy.None,
        string? strategyConfig = null
    )
    {
        var payload = new
        {
            Name = name,
            Environment = environment,
            IsEnabled = isEnabled,
            StrategyType = strategyType,
            StrategyConfig = strategyConfig,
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
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        FlagResponse? body = await response.Content.ReadFromJsonAsync<FlagResponse>(JsonOptions);
        body.ShouldNotBeNull();
        return body!;
    }
}
