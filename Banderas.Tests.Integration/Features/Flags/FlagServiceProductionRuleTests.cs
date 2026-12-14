using System.Net.Http.Json;
using Banderas.Api.Features.Audit;
using Banderas.Api.Features.Flags;
using Banderas.Api.Shared;
using Banderas.Domain.Exceptions;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// The production rule for definition updates (#148): only an Admin may change the value of a Variation that
/// a config in an Environment marked as production uses. Called on <see cref="FlagService"/> directly with a
/// <see cref="Caller"/>, no HTTP; Postgres is still needed because the service takes the Project lock.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagServiceProductionRuleTests : IntegrationTestBase
{
    private const string Project = "default";
    private const string FlagKey = "checkout.limit";
    private const string FlagRoute = $"/api/v1/projects/{Project}/flags/{FlagKey}";

    private static readonly Caller Admin = new("admin-1", "Ada Admin", Role.Admin);
    private static readonly Caller Editor = new("editor-1", "Ed Editor", Role.Editor);

    /// <summary>
    /// The menu the Flag is created with. New configs use <c>low</c>, the first Variation, as their Off
    /// Variation and in their rollout's Fallthrough, in every Environment, production included.
    /// </summary>
    private static readonly VariationRequest[] Limits =
    [
        new("low", "Number", "10"),
        new("high", "Number", "100"),
        new("none", "Number", "0"),
    ];

    public FlagServiceProductionRuleTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task UpdateFlag_EditorChangesAValueProductionServes_ThrowsForbiddenAndChangesNothingAsync()
    {
        await CreateFlagAsync();

        ForbiddenException exception = await Should.ThrowAsync<ForbiddenException>(() =>
            UpdateAsync(Editor, With("low", "11"))
        );

        exception.StatusCode.ShouldBe(403);
        exception.Message.ShouldBe(
            "Only an Admin can change the value of a Variation that an Environment marked as production "
                + "uses: 'low' in 'production'."
        );
        (await GetFlagAsync()).Variations.Single(v => v.Key == "low").Value.ShouldBe("10");
        (await ReadAuditActionsAsync()).ShouldBe(["flag.created"]);
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesAValueAnOnProductionRolloutServes_ThrowsForbiddenAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync("production", isOn: true, serves: "high");

        ForbiddenException exception = await Should.ThrowAsync<ForbiddenException>(() =>
            UpdateAsync(Editor, With("high", "1000"))
        );

        exception.Message.ShouldEndWith("uses: 'high' in 'production'.", Case.Sensitive);
    }

    [Fact]
    public async Task UpdateFlag_AdminChangesAValueProductionServes_ChangesItWithOneAuditEntryAsync()
    {
        await CreateFlagAsync();

        await UpdateAsync(Admin, With("low", "11"));

        (await GetFlagAsync()).Variations.Single(v => v.Key == "low").Value.ShouldBe("11");
        (await ReadAuditActionsAsync()).ShouldBe(["flag.created", "flag.updated"]);
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesAValueOnlyNonProductionConfigsUse_ChangesItAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync("staging", isOn: true, serves: "high");

        await UpdateAsync(Editor, With("high", "1000"));

        (await GetFlagAsync()).Variations.Single(v => v.Key == "high").Value.ShouldBe("1000");
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesMetadataResendsTheMenuAndAddsAVariation_ChangesItAsync()
    {
        await CreateFlagAsync();

        await UpdateAsync(
            Editor,
            Limits,
            name: "Basket limit",
            description: "Most items in a basket",
            tags: ["checkout"]
        );
        await UpdateAsync(Editor, [.. Limits, new("max", "Number", "1000")], name: "Basket limit");

        FlagDefinitionResponse flag = await GetFlagAsync();
        flag.Name.ShouldBe("Basket limit");
        flag.Description.ShouldBe("Most items in a basket");
        flag.Tags.ShouldBe(["checkout"]);
        flag.Variations.Select(v => v.Key).ShouldBe(["low", "high", "none", "max"]);
        (await ReadAuditActionsAsync()).ShouldBe(["flag.created", "flag.updated", "flag.updated"]);
    }

    [Fact]
    public async Task UpdateFlag_EditorRemovesAUsedVariationAndChangesAValueProductionServes_ThrowsForbiddenFirstAsync()
    {
        // Both rules refuse this request; the production rule is checked first, as on the config route.
        await CreateFlagAsync();
        await ConfigureAsync("staging", isOn: true, serves: "high");

        await Should.ThrowAsync<ForbiddenException>(() =>
            UpdateAsync(Editor, [new("low", "Number", "11"), Limits[2]])
        );
    }

    [Fact]
    public async Task UpdateFlag_EditorChangesAValueProductionServesOfAnArchivedFlag_ThrowsArchivedFirstAsync()
    {
        // An Archived Flag is 409 whatever the body (application.md), before the production rule.
        await CreateFlagAsync();
        (await Client.DeleteAsync(FlagRoute)).EnsureSuccessStatusCode();

        FlagDomainException exception = await Should.ThrowAsync<FlagDomainException>(() =>
            UpdateAsync(Editor, With("low", "11"))
        );

        exception.StatusCode.ShouldBe(409);
        exception.Message.ShouldContain("archived", Case.Sensitive);
    }

    [Fact]
    public async Task UpdateFlag_EditorRemovesOnlyAUsedVariation_StillThrowsVariationInUseAsync()
    {
        await CreateFlagAsync();
        await ConfigureAsync("staging", isOn: true, serves: "high");

        VariationInUseException exception = await Should.ThrowAsync<VariationInUseException>(() =>
            UpdateAsync(Editor, [Limits[0], Limits[2]])
        );

        exception.StatusCode.ShouldBe(409);
    }

    private async Task ConfigureAsync(string environment, bool isOn, string serves) =>
        (
            await Client.PutAsJsonAsync(
                $"{FlagRoute}/environments/{environment}",
                new
                {
                    isOn,
                    offVariation = "low",
                    rollout = new
                    {
                        type = "rules",
                        rules = Array.Empty<object>(),
                        fallthrough = new { variation = serves },
                    },
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

    private static IReadOnlyList<VariationRequest> With(string key, string value) =>
        [.. Limits.Select(v => v.Key == key ? v with { Value = value } : v)];

    private async Task UpdateAsync(
        Caller caller,
        IReadOnlyList<VariationRequest>? variations,
        string name = "Limit",
        string? description = null,
        IReadOnlyList<string>? tags = null
    )
    {
        using RepositoryScope scope = new(Factory.Services);
        FlagService service = new(scope.Projects, scope.Flags, scope.Audit);
        await service.UpdateFlagAsync(
            Project,
            FlagKey,
            new UpdateFlagDefinitionRequest(name, description, tags, variations),
            caller
        );
    }

    private async Task CreateFlagAsync() =>
        (
            await Client.PostAsJsonAsync(
                $"/api/v1/projects/{Project}/flags",
                new
                {
                    key = FlagKey,
                    name = "Limit",
                    variations = Limits,
                },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

    private async Task<FlagDefinitionResponse> GetFlagAsync()
    {
        using RepositoryScope scope = new(Factory.Services);
        return await new FlagService(scope.Projects, scope.Flags, scope.Audit).GetFlagAsync(
            Project,
            FlagKey
        );
    }

    /// <summary>The audit log's actions, oldest first.</summary>
    private async Task<string[]> ReadAuditActionsAsync()
    {
        AuditPageResponse? page = await Client.GetFromJsonAsync<AuditPageResponse>(
            "/api/v1/audit?limit=200",
            JsonOptions
        );
        page.ShouldNotBeNull();
        return [.. page!.Entries.Select(e => e.Action).Reverse()];
    }
}
