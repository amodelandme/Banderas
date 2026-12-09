using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.HealthAnalysis;

/// <summary>The wire shape of <c>POST /api/v1/projects/{project}/health-analysis</c> (#92).</summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ProjectHealthAnalysisContractTests : IntegrationTestBase
{
    public ProjectHealthAnalysisContractTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task ProjectHealthAnalysisResponse_ShapeAsync()
    {
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects/default/flags",
                new
                {
                    key = "dark-mode",
                    name = "Dark mode",
                    variations = new[]
                    {
                        new
                        {
                            key = "off",
                            kind = "Boolean",
                            value = "false",
                        },
                        new
                        {
                            key = "on",
                            kind = "Boolean",
                            value = "true",
                        },
                    },
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/v1/projects/default/health-analysis",
            new { stalenessThresholdDays = 14 }
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement root = body.RootElement;
        root.GetProperty("summary").ValueKind.ShouldBe(JsonValueKind.String);
        root.GetProperty("analyzedAt").ValueKind.ShouldBe(JsonValueKind.String);
        root.GetProperty("stalenessThresholdDays").GetInt32().ShouldBe(14);

        JsonElement assessment = root.GetProperty("flags").EnumerateArray().ShouldHaveSingleItem();
        assessment.GetProperty("key").GetString().ShouldBe("dark-mode");
        assessment.TryGetProperty("name", out _).ShouldBeFalse();
        assessment.GetProperty("status").GetString().ShouldBe("Healthy");
        assessment.GetProperty("reason").ValueKind.ShouldBe(JsonValueKind.String);
        assessment.GetProperty("recommendation").ValueKind.ShouldBe(JsonValueKind.String);
    }
}
