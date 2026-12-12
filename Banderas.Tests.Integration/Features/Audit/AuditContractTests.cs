using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Tests.Helpers;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Audit;

/// <summary>
/// Pins the audit page's JSON wire shape with raw <see cref="JsonDocument"/> parsing (#125, seam 2): exact
/// field names in order, JSON types, and no extra fields.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AuditContractTests : IntegrationTestBase
{
    public AuditContractTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task AuditPageResponse_ShapeAsync()
    {
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects/default/environments",
                new
                {
                    key = "qa",
                    name = "QA",
                    isProduction = false,
                }
            )
        ).EnsureSuccessStatusCode();
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects",
                new { key = "contract", name = "Contract" }
            )
        ).EnsureSuccessStatusCode();

        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync("/api/v1/audit?limit=1")
        );
        JsonElement root = body.RootElement;

        root.EnumerateObject().Select(p => p.Name).ShouldBe(["entries", "nextBefore"]);
        root.GetProperty("entries").ValueKind.ShouldBe(JsonValueKind.Array);
        root.GetProperty("nextBefore").ValueKind.ShouldBe(JsonValueKind.Number);

        JsonElement entry = root.GetProperty("entries").EnumerateArray().Single();
        entry
            .EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe([
                "id",
                "occurredAt",
                "actor",
                "action",
                "project",
                "environment",
                "target",
                "changes",
            ]);
        entry.GetProperty("id").GetInt64().ShouldBe(root.GetProperty("nextBefore").GetInt64());
        entry.GetProperty("occurredAt").TryGetDateTime(out _).ShouldBeTrue();
        entry.GetProperty("actor").EnumerateObject().Select(p => p.Name).ShouldBe(["id", "name"]);
        entry
            .GetProperty("actor")
            .GetProperty("id")
            .GetString()
            .ShouldBe(TestAuthentication.UserId);
        entry.GetProperty("actor").GetProperty("name").GetString().ShouldBe("Test User");
        entry.GetProperty("action").GetString().ShouldBe("project.created");
        entry.GetProperty("project").GetString().ShouldBe("contract");
        entry.GetProperty("environment").ValueKind.ShouldBe(JsonValueKind.Null);
        entry.GetProperty("target").GetString().ShouldBe("contract");

        JsonElement changes = entry.GetProperty("changes");
        changes.ValueKind.ShouldBe(JsonValueKind.Object);
        changes.EnumerateObject().Select(p => p.Name).ShouldBe(["key", "name"]);
        JsonElement name = changes.GetProperty("name");
        name.EnumerateObject().Select(p => p.Name).ShouldBe(["before", "after"]);
        name.GetProperty("before").ValueKind.ShouldBe(JsonValueKind.Null);
        name.GetProperty("after").GetString().ShouldBe("Contract");
    }

    [Fact]
    public async Task AuditPageResponse_LastPage_HasANullCursorAsync()
    {
        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync("/api/v1/audit"));

        body.RootElement.GetProperty("entries").GetArrayLength().ShouldBe(0);
        body.RootElement.GetProperty("nextBefore").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
