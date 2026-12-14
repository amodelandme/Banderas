using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Api.Features.Flags;
using Banderas.Api.Shared;
using Banderas.Domain.Exceptions;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// The production rule (#124, ADR-0012): only an Admin may change a Flag's config in an Environment marked
/// as production. Called on <see cref="FlagConfigService"/> directly with a <see cref="Caller"/>, no HTTP;
/// Postgres is still needed because the service takes the Project lock.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagConfigServiceProductionRuleTests : IntegrationTestBase
{
    private const string Project = "default";
    private const string FlagKey = "checkout.new-header";

    private static readonly Caller Admin = new("admin-1", "Ada Admin", Role.Admin);
    private static readonly Caller Editor = new("editor-1", "Ed Editor", Role.Editor);

    public FlagConfigServiceProductionRuleTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task UpdateConfig_EditorInProductionEnvironment_ThrowsForbiddenAndChangesNothingAsync()
    {
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        FlagConfigService service = new(scope.Projects, scope.Flags, scope.Audit);

        ForbiddenException exception = await Should.ThrowAsync<ForbiddenException>(() =>
            service.UpdateConfigAsync(Project, FlagKey, "production", TurnOn(), Editor)
        );

        exception.StatusCode.ShouldBe(403);
        exception.Message.ShouldBe(
            "Only an Admin can change a Flag's config in 'production', an Environment marked as production."
        );
        (await GetConfigAsync("production")).IsOn.ShouldBeFalse();
    }

    [Fact]
    public async Task UpdateConfig_EditorInNonProductionEnvironment_ChangesTheConfigAsync()
    {
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        FlagConfigService service = new(scope.Projects, scope.Flags, scope.Audit);

        await service.UpdateConfigAsync(Project, FlagKey, "staging", TurnOn(), Editor);

        (await GetConfigAsync("staging")).IsOn.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateConfig_AdminInProductionEnvironment_ChangesTheConfigAsync()
    {
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        FlagConfigService service = new(scope.Projects, scope.Flags, scope.Audit);

        await service.UpdateConfigAsync(Project, FlagKey, "production", TurnOn(), Admin);

        (await GetConfigAsync("production")).IsOn.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateConfig_EditorInProductionEnvironmentOfUnknownFlag_ThrowsForbiddenBeforeTheLookupAsync()
    {
        // The rule is checked as soon as the Environment is loaded, so an Editor learns nothing about which
        // Flags exist from a production config route.
        using RepositoryScope scope = new(Factory.Services);
        FlagConfigService service = new(scope.Projects, scope.Flags, scope.Audit);

        await Should.ThrowAsync<ForbiddenException>(() =>
            service.UpdateConfigAsync(Project, "no.such-flag", "production", TurnOn(), Editor)
        );
    }

    private async Task CreateFlagAsync() =>
        (
            await Client.PostAsJsonAsync(
                $"/api/v1/projects/{Project}/flags",
                new
                {
                    key = FlagKey,
                    name = "New header",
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

    private async Task<EnvironmentConfigResponse> GetConfigAsync(string environment)
    {
        using RepositoryScope scope = new(Factory.Services);
        return await new FlagConfigService(scope.Projects, scope.Flags, scope.Audit).GetConfigAsync(
            Project,
            FlagKey,
            environment
        );
    }

    private static UpdateEnvironmentConfigRequest TurnOn() =>
        new(
            IsOn: true,
            OffVariation: "off",
            JsonElement.Parse("""{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""")
        );
}
