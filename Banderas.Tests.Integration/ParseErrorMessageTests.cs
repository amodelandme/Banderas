using System.Net.Http.Json;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration;

/// <summary>
/// A request body the JSON parser rejects gives a 400 that names the bad field but no internal type
/// (input security model §6: no entity names in HTTP responses).
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ParseErrorMessageTests : IntegrationTestBase
{
    public ParseErrorMessageTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task UnknownFieldOnAV1Request_NamesTheFieldButNoTypeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/v1/projects",
            new
            {
                key = "web-app",
                name = "Web App",
                owner = "someone",
            },
            JsonOptions
        );

        await AssertNoTypeNamesAsync(response, "$.owner");
    }

    [Fact]
    public async Task UnconvertibleValueOnAnOldRoute_NamesTheFieldButNoTypeAsync()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            "/api/flags",
            new
            {
                name = "leaky",
                environment = "Mars",
                isEnabled = true,
                strategyType = "None",
            },
            JsonOptions
        );

        await AssertNoTypeNamesAsync(response, "$.environment");
    }

    private async Task AssertNoTypeNamesAsync(HttpResponseMessage response, string field)
    {
        string raw = await response.Content.ReadAsStringAsync();
        raw.ShouldNotContain("Banderas.", Case.Sensitive);
        raw.ShouldNotContain(".NET", Case.Sensitive);

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain(field);
    }
}
