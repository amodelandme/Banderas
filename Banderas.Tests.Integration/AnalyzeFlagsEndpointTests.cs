using System.Net;
using System.Net.Http.Json;
using Banderas.Application.DTOs;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration;

[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AnalyzeFlagsEndpointTests : IntegrationTestBase
{
    private readonly BanderasApiFactory _factory;

    public AnalyzeFlagsEndpointTests(BanderasApiFactory factory)
        : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_EmptyBody_Returns200WithStructuredResponseAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync("/api/flags/health", new { });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        FlagHealthAnalysisResponse? body =
            await response.Content.ReadFromJsonAsync<FlagHealthAnalysisResponse>(JsonOptions);

        body.ShouldNotBeNull();
        body!.Summary.ShouldNotBeNullOrWhiteSpace();
        body.StalenessThresholdDays.ShouldBe(30);
        body.Flags.ShouldNotBeNull();
        body.AnalyzedAt.ShouldNotBe(default);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_WithThreshold_UsesSuppliedThresholdAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags/health",
            new { stalenessThresholdDays = 7 }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        FlagHealthAnalysisResponse? body =
            await response.Content.ReadFromJsonAsync<FlagHealthAnalysisResponse>(JsonOptions);

        body!.StalenessThresholdDays.ShouldBe(7);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_ThresholdZero_Returns400Async()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags/health",
            new { stalenessThresholdDays = 0 }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertProblemContentType(response);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_ThresholdTooHigh_Returns400Async()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags/health",
            new { stalenessThresholdDays = 366 }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertProblemContentType(response);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_AnalyzedAt_IsUtcAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync("/api/flags/health", new { });

        FlagHealthAnalysisResponse? body =
            await response.Content.ReadFromJsonAsync<FlagHealthAnalysisResponse>(JsonOptions);

        body!.AnalyzedAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task PostHealth_WhenAiAnalyzerThrows_Returns503ProblemDetailsAsync()
    {
        using HttpClient client = _factory.CreateClientWithThrowingAiFlagAnalyzer();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/flags/health", new { });

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        AssertProblemContentType(response);

        ProblemDetails? body = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.Type.ShouldBe("https://tools.ietf.org/html/rfc9110#section-15.6.4");
        body.Title.ShouldBe("Flag health analysis is currently unavailable.");
        body.Status.ShouldBe((int)HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task GetFlags_WhenAiAnalyzerThrows_Returns200Async()
    {
        using HttpClient client = _factory.CreateClientWithThrowingAiFlagAnalyzer();

        HttpResponseMessage response = await client.GetAsync("/api/flags?environment=Development");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
