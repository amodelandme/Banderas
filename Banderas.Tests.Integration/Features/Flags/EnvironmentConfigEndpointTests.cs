using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// A Flag's config in one Environment, on <c>/api/v1/projects/{project}/flags/{key}/environments/{environment}</c>
/// (#89): every status code, and that one Environment's change never reaches another.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class EnvironmentConfigEndpointTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string FlagKey = "checkout.new-header";
    private const string StagingRoute = $"{FlagsRoute}/{FlagKey}/environments/staging";
    private const string ProductionRoute = $"{FlagsRoute}/{FlagKey}/environments/production";

    public EnvironmentConfigEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    private async Task CreateFlagAsync(string key = FlagKey) =>
        (
            await Client.PostAsJsonAsync(
                FlagsRoute,
                new
                {
                    key,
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

    /// <summary>PUTs a raw JSON body, so tests control exactly what the server parses.</summary>
    private Task<HttpResponseMessage> PutConfigAsync(string json, string route = StagingRoute) =>
        Client.PutAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));

    private static string ConfigJson(
        bool isOn = true,
        string offVariation = "off",
        string rollout =
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":25.5},{"variation":"off","weight":74.5}]}}"""
    ) =>
        $$"""{"isOn":{{(isOn ? "true" : "false")}},"offVariation":"{{offVariation}}","rollout":{{rollout}}}""";

    // ---------------------------------------------------------------- Happy path

    [Fact]
    public async Task GetConfig_NewFlag_IsOffAndServesTheFirstVariationAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await Client.GetAsync(StagingRoute);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement config = body.RootElement;
        config.GetProperty("environment").GetString().ShouldBe("staging");
        config.GetProperty("isOn").GetBoolean().ShouldBeFalse();
        config.GetProperty("offVariation").GetString().ShouldBe("off");
        using JsonDocument expected = JsonDocument.Parse(
            """{"type":"rules","rules":[],"fallthrough":{"variation":"off"}}"""
        );
        JsonElement.DeepEquals(config.GetProperty("rollout"), expected.RootElement).ShouldBeTrue();
    }

    [Fact]
    public async Task PutConfig_ReplacesTheConfig_AndGetReturnsItAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(
            ConfigJson(isOn: true, offVariation: "on")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync(StagingRoute));
        JsonElement config = body.RootElement;
        config.GetProperty("isOn").GetBoolean().ShouldBeTrue();
        config.GetProperty("offVariation").GetString().ShouldBe("on");
        JsonElement rollout = config.GetProperty("rollout");
        rollout.GetProperty("type").GetString().ShouldBe("rules");
        JsonElement split = rollout.GetProperty("fallthrough").GetProperty("split");
        split[0].GetProperty("variation").GetString().ShouldBe("on");
        split[0].GetProperty("weight").GetDecimal().ShouldBe(25.5m);
        split[1].GetProperty("variation").GetString().ShouldBe("off");
        split[1].GetProperty("weight").GetDecimal().ShouldBe(74.5m);
    }

    [Fact]
    public async Task PutConfig_InStaging_LeavesProductionUnchangedAsync()
    {
        await CreateFlagAsync();
        using JsonDocument before = await ReadRawJsonAsync(await Client.GetAsync(ProductionRoute));

        (await PutConfigAsync(ConfigJson(isOn: true, offVariation: "on"))).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        using JsonDocument after = await ReadRawJsonAsync(await Client.GetAsync(ProductionRoute));
        after.RootElement.GetRawText().ShouldBe(before.RootElement.GetRawText());
        after.RootElement.GetProperty("isOn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task PutConfig_AcceptsTypeAfterTheOtherFieldsAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(
            ConfigJson(rollout: """{"rules":[],"fallthrough":{"variation":"on"},"type":"rules"}""")
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task PutConfig_StoresRolesExactly_WithoutSanitizingAsync()
    {
        await CreateFlagAsync();

        (
            await PutConfigAsync(
                ConfigJson(
                    rollout: """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["<b>Beta</b>"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
                )
            )
        ).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync(StagingRoute));
        body.RootElement.GetProperty("rollout")
            .GetProperty("rules")[0]
            .GetProperty("conditions")[0]
            .GetProperty("values")
            .EnumerateArray()
            .Single()
            .GetString()
            .ShouldBe("<b>Beta</b>");
    }

    [Fact]
    public async Task PutConfig_ShowsInTheFlagsEnvironmentsAsync()
    {
        await CreateFlagAsync();

        (await PutConfigAsync(ConfigJson(isOn: true))).EnsureSuccessStatusCode();

        using JsonDocument flag = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/{FlagKey}")
        );
        flag.RootElement.GetProperty("environments")
            .EnumerateArray()
            .Select(c =>
                (c.GetProperty("environment").GetString(), c.GetProperty("isOn").GetBoolean())
            )
            .ShouldBe([("development", false), ("staging", true), ("production", false)]);
    }

    // ---------------------------------------------------------------- 400: rollout

    [Theory]
    [InlineData("""{"type":"gradual","variation":"on"}""")]
    [InlineData("""{"variation":"on"}""")]
    [InlineData("""{"type":"rules","rules":[]}""")]
    // The types #160 converted to rules and removed: a breaking change to the management API.
    [InlineData("""{"type":"everyone","variation":"on"}""")]
    [InlineData("""{"type":"percentage","percentage":50,"variation":"on","otherwise":"off"}""")]
    [InlineData("""{"type":"roles","roles":["beta"],"variation":"on","otherwise":"off"}""")]
    [InlineData("\"rules\"")]
    [InlineData("null")]
    public async Task PutConfig_InvalidRollout_Returns400WithRolloutErrorsAsync(string rollout)
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(ConfigJson(rollout: rollout));

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe(["Rollout"]);
        problem.Errors["Rollout"].ShouldAllBe(message => !message.Contains("Banderas."));
    }

    [Fact]
    public async Task PutConfig_UnknownRolloutField_NamesItAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(
            ConfigJson(
                rollout: """{"type":"rules","rules":[],"fallthrough":{"variation":"on"},"otherwise":"off"}"""
            )
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe(["Rollout.otherwise"]);
        problem
            .Errors["Rollout.otherwise"]
            .ShouldHaveSingleItem()
            .ShouldContain("'otherwise'", Case.Sensitive);
    }

    [Fact]
    public async Task PutConfig_InvalidRollout_ChangesNothingAsync()
    {
        await CreateFlagAsync();

        await PutConfigAsync(ConfigJson(rollout: """{"type":"gradual"}"""));

        using JsonDocument body = await ReadRawJsonAsync(await Client.GetAsync(StagingRoute));
        body.RootElement.GetProperty("isOn").GetBoolean().ShouldBeFalse();
    }

    // ---------------------------------------------------------------- 400: menu and fields

    [Fact]
    public async Task PutConfig_OffVariationNotInTheMenu_Returns400Async()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(ConfigJson(offVariation: "maybe"));

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe(["OffVariation"]);
        problem
            .Errors["OffVariation"]
            .ShouldHaveSingleItem()
            .ShouldContain("'maybe'", Case.Sensitive);
    }

    [Theory]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"variation":"maybe"}}""",
        "fallthrough.variation",
        "'maybe'"
    )]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":50},{"variation":"OFF","weight":50}]}}""",
        "fallthrough.split[1].variation",
        "'OFF'"
    )]
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"later"}}],"fallthrough":{"variation":"off"}}""",
        "rules[0].serve.variation",
        "'later'"
    )]
    public async Task PutConfig_RolloutVariationNotInTheMenu_Returns400NamingTheFieldAsync(
        string rollout,
        string field,
        string missingKey
    )
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(ConfigJson(rollout: rollout));

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe([$"Rollout.{field}"]);
        string error = problem.Errors[$"Rollout.{field}"].ShouldHaveSingleItem();
        error.ShouldContain(missingKey, Case.Sensitive);
        error.ShouldContain($"'{field}'", Case.Sensitive);
    }

    [Fact]
    public async Task PutConfig_OffVariationAndRolloutBothNotInTheMenu_ReportsBothAsync()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(
            ConfigJson(
                offVariation: "maybe",
                rollout: """{"type":"rules","rules":[],"fallthrough":{"variation":"later"}}"""
            )
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldBe(
            ["OffVariation", "Rollout.fallthrough.variation"],
            ignoreOrder: true
        );
    }

    [Theory]
    [InlineData(
        """{"offVariation":"off","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}""",
        "IsOn"
    )]
    [InlineData(
        """{"isOn":true,"rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}}""",
        "OffVariation"
    )]
    [InlineData("""{"isOn":true,"offVariation":"off"}""", "Rollout")]
    public async Task PutConfig_MissingField_Returns400Async(string json, string field)
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(json);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain(field);
    }

    [Fact]
    public async Task PutConfig_UnknownField_Returns400Async()
    {
        await CreateFlagAsync();

        HttpResponseMessage response = await PutConfigAsync(
            """{"isOn":true,"offVariation":"off","rollout":{"type":"rules","rules":[],"fallthrough":{"variation":"on"}},"environment":"production"}"""
        );

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain("$.environment");
    }

    [Theory]
    [InlineData($"{FlagsRoute}/{FlagKey}/environments/Staging")]
    [InlineData($"{FlagsRoute}/Bad Key/environments/staging")]
    [InlineData("/api/v1/projects/Default/flags/checkout.new-header/environments/staging")]
    public async Task Config_MalformedRouteKey_Returns400Async(string route)
    {
        await CreateFlagAsync();

        await ReadProblemDetailsAsync(await Client.GetAsync(route), HttpStatusCode.BadRequest);
        await ReadProblemDetailsAsync(
            await PutConfigAsync(ConfigJson(), route),
            HttpStatusCode.BadRequest
        );
    }

    // ---------------------------------------------------------------- 404

    [Theory]
    [InlineData(
        "/api/v1/projects/missing/flags/checkout.new-header/environments/staging",
        "Project"
    )]
    [InlineData($"{FlagsRoute}/{FlagKey}/environments/qa", "Environment")]
    [InlineData($"{FlagsRoute}/missing/environments/staging", "Flag")]
    public async Task Config_UnknownProjectEnvironmentOrFlag_Returns404Async(
        string route,
        string missing
    )
    {
        await CreateFlagAsync();

        ProblemDetails get = await ReadProblemDetailsAsync(
            await Client.GetAsync(route),
            HttpStatusCode.NotFound
        );
        ProblemDetails put = await ReadProblemDetailsAsync(
            await PutConfigAsync(ConfigJson(), route),
            HttpStatusCode.NotFound
        );
        get.Detail.ShouldNotBeNull().ShouldContain(missing, Case.Sensitive);
        put.Detail.ShouldNotBeNull().ShouldContain(missing, Case.Sensitive);
    }

    [Fact]
    public async Task GetConfig_ArchivedFlag_Returns404Async()
    {
        await CreateFlagAsync();
        (await Client.DeleteAsync($"{FlagsRoute}/{FlagKey}")).EnsureSuccessStatusCode();

        await ReadProblemDetailsAsync(await Client.GetAsync(StagingRoute), HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- 409

    [Fact]
    public async Task PutConfig_ArchivedFlag_Returns409Async()
    {
        await CreateFlagAsync();
        (await Client.DeleteAsync($"{FlagsRoute}/{FlagKey}")).EnsureSuccessStatusCode();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await PutConfigAsync(ConfigJson()),
            HttpStatusCode.Conflict
        );
        problem.Detail.ShouldNotBeNull().ShouldContain("archived", Case.Sensitive);
    }

    [Fact]
    public async Task PutConfig_ArchivedFlagWithAnOffVariationNotInTheMenu_Returns409Async()
    {
        // The archived check comes before the menu check: a retired Flag takes no change at all.
        await CreateFlagAsync();
        (await Client.DeleteAsync($"{FlagsRoute}/{FlagKey}")).EnsureSuccessStatusCode();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await PutConfigAsync(ConfigJson(offVariation: "not-in-menu")),
            HttpStatusCode.Conflict
        );
        problem.Detail.ShouldNotBeNull().ShouldContain("archived", Case.Sensitive);
    }

    [Fact]
    public async Task ConcurrentConfigEdit_SecondSave_ThrowsFlagConcurrencyExceptionAsync()
    {
        await CreateFlagAsync();
        const string Rollout = """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}""";

        using IServiceScope scopeA = Factory.Services.CreateScope();
        using IServiceScope scopeB = Factory.Services.CreateScope();
        ProjectRepository projects = scopeA.ServiceProvider.GetRequiredService<ProjectRepository>();
        Project project = (await projects.GetByKeyAsync("default"))!;
        Domain.Entities.Environment staging = (
            await projects.GetEnvironmentsAsync(project.Id)
        ).Single(e => e.Key == "staging");
        FlagDefinitionRepository repoA =
            scopeA.ServiceProvider.GetRequiredService<FlagDefinitionRepository>();
        FlagDefinitionRepository repoB =
            scopeB.ServiceProvider.GetRequiredService<FlagDefinitionRepository>();
        FlagDefinition flagA = (await repoA.GetByKeyForUpdateAsync(project.Id, FlagKey))!;
        FlagDefinition flagB = (await repoB.GetByKeyForUpdateAsync(project.Id, FlagKey))!;

        flagA.Configure(staging, isOn: true, offVariation: "off", Rollout);
        await repoA.SaveChangesAsync();
        flagB.Configure(staging, isOn: false, offVariation: "on", Rollout);

        FlagConcurrencyException thrown = await Should.ThrowAsync<FlagConcurrencyException>(() =>
            repoB.SaveChangesAsync()
        );
        thrown.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
    }

    // ---------------------------------------------------------------- Project lock

    [Fact]
    public async Task PutConfig_WaitsForTheProjectLockAsync()
    {
        await CreateFlagAsync();
        using RepositoryScope scope = new(Factory.Services);
        await using IDbContextTransaction other =
            await scope.DbContext.Database.BeginTransactionAsync();
        await scope.DbContext.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Key" = 'default' FOR NO KEY UPDATE"""
        );

        Task<HttpResponseMessage> put = PutConfigAsync(ConfigJson());
        await Should.ThrowAsync<TimeoutException>(
            () => put.WaitAsync(TimeSpan.FromMilliseconds(500)),
            "The config update should wait for the Project lock."
        );
        await other.CommitAsync();

        (await put).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
