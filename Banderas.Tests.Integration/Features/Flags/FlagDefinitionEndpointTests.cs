using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>Flag definitions on <c>/api/v1/projects/{project}/flags</c> (#88): every route and status code.</summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagDefinitionEndpointTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";

    private static readonly string[] MessyTags = [" UI ", "ui", "Theme"];

    public FlagDefinitionEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    private static object FlagBody(
        string key = "checkout.new-header",
        string name = "New header",
        object[]? variations = null
    ) =>
        new
        {
            key,
            name,
            description = "Shows the new checkout header.",
            tags = new[] { "checkout" },
            variations = variations
                ?? new object[]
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
        };

    private Task<HttpResponseMessage> CreateFlagAsync(object body, string route = FlagsRoute) =>
        Client.PostAsJsonAsync(route, body, JsonOptions);

    private static void AssertDefaultConfigs(
        JsonElement flag,
        string firstVariation,
        params string[] environments
    )
    {
        JsonElement[] configs = [.. flag.GetProperty("environments").EnumerateArray()];
        configs.Select(c => c.GetProperty("environment").GetString()).ShouldBe(environments);
        foreach (JsonElement config in configs)
        {
            config.GetProperty("isOn").GetBoolean().ShouldBeFalse();
            config.GetProperty("offVariation").GetString().ShouldBe(firstVariation);
            JsonElement rollout = config.GetProperty("rollout");
            rollout.GetProperty("type").GetString().ShouldBe("rules");
            rollout.GetProperty("rules").GetArrayLength().ShouldBe(0);
            rollout
                .GetProperty("fallthrough")
                .GetProperty("variation")
                .GetString()
                .ShouldBe(firstVariation);
        }
    }

    // ---------------------------------------------------------------- Create

    [Fact]
    public async Task CreateFlag_Returns201WithAnOffConfigInEveryEnvironmentAsync()
    {
        HttpResponseMessage response = await CreateFlagAsync(FlagBody());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location!.AbsolutePath.ShouldBe(
            "/api/v1/projects/default/flags/checkout.new-header"
        );

        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.GetProperty("key").GetString().ShouldBe("checkout.new-header");
        AssertDefaultConfigs(body.RootElement, "off", "development", "staging", "production");
    }

    // ---------------------------------------------------------------- Eager configs on Environment create

    [Fact]
    public async Task CreateEnvironment_AddsAnOffConfigToEveryLiveFlagAsync()
    {
        (await CreateFlagAsync(FlagBody(key: "alpha"))).EnsureSuccessStatusCode();
        (
            await CreateFlagAsync(
                FlagBody(
                    key: "beta",
                    variations:
                    [
                        new
                        {
                            key = "small",
                            kind = "Number",
                            value = "1",
                        },
                        new
                        {
                            key = "large",
                            kind = "Number",
                            value = "10",
                        },
                    ]
                )
            )
        ).EnsureSuccessStatusCode();

        HttpResponseMessage environment = await Client.PostAsJsonAsync(
            "/api/v1/projects/default/environments",
            new
            {
                key = "qa",
                name = "QA",
                isProduction = false,
            },
            JsonOptions
        );
        environment.StatusCode.ShouldBe(HttpStatusCode.Created);

        using JsonDocument alpha = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/alpha")
        );
        AssertDefaultConfigs(
            alpha.RootElement,
            "off",
            "development",
            "staging",
            "production",
            "qa"
        );
        using JsonDocument beta = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/beta")
        );
        AssertDefaultConfigs(
            beta.RootElement,
            "small",
            "development",
            "staging",
            "production",
            "qa"
        );
    }

    [Fact]
    public async Task CreateEnvironment_SkipsArchivedFlagsAsync()
    {
        (await CreateFlagAsync(FlagBody(key: "retired"))).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"{FlagsRoute}/retired")).StatusCode.ShouldBe(
            HttpStatusCode.NoContent
        );

        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects/default/environments",
                new
                {
                    key = "qa",
                    name = "QA",
                    isProduction = false,
                },
                JsonOptions
            )
        ).StatusCode.ShouldBe(HttpStatusCode.Created);

        using RepositoryScope scope = new(Factory.Services);
        int qaConfigs = await scope
            .DbContext.EnvironmentConfigs.Join(
                scope.DbContext.Environments.Where(e => e.Key == "qa"),
                c => c.EnvironmentId,
                e => e.Id,
                (c, _) => c
            )
            .CountAsync();
        qaConfigs.ShouldBe(0);
    }

    [Fact]
    public async Task CreateFlag_InAProjectWithoutEnvironments_HasNoConfigsAsync()
    {
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects",
                new { key = "empty", name = "Empty" },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();

        HttpResponseMessage response = await CreateFlagAsync(
            FlagBody(),
            "/api/v1/projects/empty/flags"
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.GetProperty("environments").GetArrayLength().ShouldBe(0);
    }

    // ---------------------------------------------------------------- Create: input handling

    [Fact]
    public async Task CreateFlag_CleansKeyNameDescriptionAndTagsAsync()
    {
        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "  dark-mode ",
                name = " Dark\u0007 mode  ",
                description = "   ",
                tags = MessyTags,
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/dark-mode")
        );
        body.RootElement.GetProperty("name").GetString().ShouldBe("Dark mode");
        body.RootElement.GetProperty("description").ValueKind.ShouldBe(JsonValueKind.Null);
        body.RootElement.GetProperty("tags")
            .EnumerateArray()
            .Select(t => t.GetString())
            .ShouldBe(["ui", "theme"]);
    }

    [Fact]
    public async Task CreateFlag_With21TagsThatNormalizeTo20_StoresThe20Async()
    {
        string[] tags = [.. Enumerable.Range(1, 20).Select(i => $"tag-{i}"), " TAG-1 "];

        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "many-tags",
                name = "Many tags",
                tags,
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        using JsonDocument body = await ReadRawJsonAsync(response);
        body.RootElement.GetProperty("tags")
            .EnumerateArray()
            .Select(t => t.GetString())
            .ShouldBe([.. Enumerable.Range(1, 20).Select(i => $"tag-{i}")]);
    }

    [Fact]
    public async Task CreateFlag_With21DistinctTags_Returns400OnTagsAsync()
    {
        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "too-many-tags",
                name = "Too many tags",
                tags = Enumerable.Range(1, 21).Select(i => $"tag-{i}").ToArray(),
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey("Tags");
        problem.Errors["Tags"].ShouldBe(["Tags may not contain more than 20 entries."]);
    }

    [Fact]
    public async Task CreateFlag_VariationKeyWithTrailingNewline_Returns400Async()
    {
        // KI-010: a key pattern ending in `$` matched just before a final "\n".
        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "trailing-newline",
                name = "Trailing newline",
                variations = new[]
                {
                    new
                    {
                        key = "on\n",
                        kind = "Boolean",
                        value = "true",
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.ShouldContainKey("Variations");
    }

    [Fact]
    public async Task CreateFlag_WithASalt_Returns400Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "salty",
                name = "Salty",
                salt = "00000000000000000000000000000000",
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("$.salt");
    }

    [Theory]
    [InlineData("Upper", "New header", "Key")]
    [InlineData(".dot-first", "New header", "Key")]
    [InlineData("has:colon", "New header", "Key")]
    [InlineData("", "New header", "Key")]
    [InlineData("valid", "", "Name")]
    [InlineData("valid", "   ", "Name")]
    public async Task CreateFlag_InvalidKeyOrName_Returns400Async(
        string key,
        string name,
        string field
    )
    {
        HttpResponseMessage response = await CreateFlagAsync(FlagBody(key: key, name: name));

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain(field);
    }

    [Fact]
    public async Task CreateFlag_A101CharacterKey_Returns400Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(FlagBody(key: new string('k', 101)));

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("Key");
    }

    [Fact]
    public async Task CreateFlag_A201CharacterName_Returns400Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(FlagBody(name: new string('n', 201)));

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("Name");
    }

    [Fact]
    public async Task CreateFlag_EmptyMenu_Returns400Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(FlagBody(variations: []));

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("Variations");
    }

    [Fact]
    public async Task CreateFlag_UnknownProject_Returns404Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(
            FlagBody(),
            "/api/v1/projects/nope/flags"
        );

        await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateFlag_TakenKey_Returns409Async()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();

        HttpResponseMessage response = await CreateFlagAsync(FlagBody(name: "Another"));

        await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateFlag_KeyOfAnArchivedFlag_Returns409Async()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header")).EnsureSuccessStatusCode();

        HttpResponseMessage response = await CreateFlagAsync(FlagBody());

        await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateFlag_SameKeyInAnotherProject_Returns201Async()
    {
        (
            await Client.PostAsJsonAsync(
                "/api/v1/projects",
                new { key = "other", name = "Other" },
                JsonOptions
            )
        ).EnsureSuccessStatusCode();
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();

        HttpResponseMessage response = await CreateFlagAsync(
            FlagBody(),
            "/api/v1/projects/other/flags"
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Database_RejectsReusingTheKeyOfAnArchivedFlagAsync()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header")).EnsureSuccessStatusCode();

        using RepositoryScope scope = new(Factory.Services);
        Project project = await scope.DbContext.Projects.SingleAsync(p => p.Key == "default");
        scope.DbContext.FlagDefinitions.Add(
            new FlagDefinition(
                project,
                "checkout.new-header",
                "Reused",
                [new Variation("off", VariationKind.Boolean, "false")],
                []
            )
        );

        DbUpdateException ex = await Should.ThrowAsync<DbUpdateException>(() =>
            scope.DbContext.SaveChangesAsync()
        );
        ex.InnerException.ShouldBeOfType<PostgresException>()
            .ConstraintName.ShouldBe("ux_flag_definitions_project_key");
    }

    // ---------------------------------------------------------------- List and get

    [Fact]
    public async Task GetFlags_ListsLiveFlagsByKeyAndLeavesOutArchivedOnesAsync()
    {
        foreach (string key in new[] { "zeta", "alpha", "retired" })
        {
            (await CreateFlagAsync(FlagBody(key: key))).EnsureSuccessStatusCode();
        }
        (await Client.DeleteAsync($"{FlagsRoute}/retired")).EnsureSuccessStatusCode();

        using JsonDocument list = await ReadRawJsonAsync(await Client.GetAsync(FlagsRoute));

        list.RootElement.EnumerateArray()
            .Select(f => f.GetProperty("key").GetString())
            .ShouldBe(["alpha", "zeta"]);
    }

    [Fact]
    public async Task GetFlags_UnknownProject_Returns404Async()
    {
        await ReadProblemDetailsAsync(
            await Client.GetAsync("/api/v1/projects/nope/flags"),
            HttpStatusCode.NotFound
        );
    }

    [Fact]
    public async Task GetFlag_ReturnsTheDefinitionAsync()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();

        using JsonDocument body = await ReadRawJsonAsync(
            await Client.GetAsync($"{FlagsRoute}/checkout.new-header")
        );

        JsonElement flag = body.RootElement;
        flag.GetProperty("name").GetString().ShouldBe("New header");
        flag.GetProperty("description").GetString().ShouldBe("Shows the new checkout header.");
        flag.GetProperty("variations")
            .EnumerateArray()
            .Select(v => v.GetProperty("key").GetString())
            .ShouldBe(["off", "on"]);
        AssertDefaultConfigs(flag, "off", "development", "staging", "production");
    }

    [Fact]
    public async Task GetFlag_UnknownKey_Returns404Async()
    {
        await ReadProblemDetailsAsync(
            await Client.GetAsync($"{FlagsRoute}/missing"),
            HttpStatusCode.NotFound
        );
    }

    [Fact]
    public async Task GetFlag_ArchivedFlag_Returns404Async()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header")).EnsureSuccessStatusCode();

        await ReadProblemDetailsAsync(
            await Client.GetAsync($"{FlagsRoute}/checkout.new-header"),
            HttpStatusCode.NotFound
        );
    }

    [Theory]
    [InlineData("Upper")]
    [InlineData("-dash-first")]
    public async Task GetFlag_MalformedKeyInRoute_Returns400Async(string key)
    {
        await ReadProblemDetailsAsync(
            await Client.GetAsync($"{FlagsRoute}/{key}"),
            HttpStatusCode.BadRequest
        );
    }

    [Fact]
    public async Task GetFlag_MalformedProjectInRoute_Returns400Async()
    {
        await ReadProblemDetailsAsync(
            await Client.GetAsync("/api/v1/projects/Not.Valid/flags/x"),
            HttpStatusCode.BadRequest
        );
    }

    // ---------------------------------------------------------------- Archive

    [Fact]
    public async Task ArchiveFlag_Returns204Async()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();

        HttpResponseMessage response = await Client.DeleteAsync(
            $"{FlagsRoute}/checkout.new-header"
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ArchiveFlag_Twice_Returns409Async()
    {
        // The same answer as any other change to an Archived Flag (PUT definition or config).
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header")).EnsureSuccessStatusCode();

        ProblemDetails problem = await ReadProblemDetailsAsync(
            await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header"),
            HttpStatusCode.Conflict
        );
        problem.Title.ShouldBe("Conflict");
        problem.Detail.ShouldNotBeNull().ShouldContain("archived", Case.Sensitive);
    }

    [Fact]
    public async Task ArchiveFlag_UnknownKey_Returns404Async()
    {
        await ReadProblemDetailsAsync(
            await Client.DeleteAsync($"{FlagsRoute}/never.existed"),
            HttpStatusCode.NotFound
        );
    }

    [Fact]
    public async Task ArchiveFlag_UnknownProject_Returns404Async()
    {
        await ReadProblemDetailsAsync(
            await Client.DeleteAsync("/api/v1/projects/nope/flags/x"),
            HttpStatusCode.NotFound
        );
    }

    [Fact]
    public async Task ArchiveFlag_ChangedSinceItWasRead_ThrowsTheConcurrency409Async()
    {
        (await CreateFlagAsync(FlagBody())).EnsureSuccessStatusCode();
        using RepositoryScope scope = new(Factory.Services);
        Project project = await scope.DbContext.Projects.SingleAsync(p => p.Key == "default");
        FlagDefinition stale = (
            await scope.Flags.GetByKeyForUpdateAsync(project.Id, "checkout.new-header")
        )!;

        (await Client.DeleteAsync($"{FlagsRoute}/checkout.new-header")).EnsureSuccessStatusCode();
        stale.Archive();

        FlagConcurrencyException ex = await Should.ThrowAsync<FlagConcurrencyException>(() =>
            scope.Flags.SaveChangesAsync()
        );
        ex.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task CreateFlag_DescriptionPaddedPast500Characters_IsAcceptedAfterCleaningAsync()
    {
        string description = "  " + new string('d', 500) + "  ";

        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "padded",
                name = "Padded",
                description,
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task CreateFlag_A501CharacterDescription_Returns400Async()
    {
        HttpResponseMessage response = await CreateFlagAsync(
            new
            {
                key = "long",
                name = "Long",
                description = new string('d', 501),
                variations = new[]
                {
                    new
                    {
                        key = "off",
                        kind = "Boolean",
                        value = "false",
                    },
                },
            }
        );

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("Description");
    }
}
