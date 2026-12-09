using System.Net;
using System.Net.Http.Json;
using Banderas.Api.Features.Projects;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Projects;

/// <summary>Projects and Environments on <c>/api/v1/projects</c> (#87): every route and status code.</summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ProjectEndpointTests : IntegrationTestBase
{
    private const string ProjectsRoute = "/api/v1/projects";

    public ProjectEndpointTests(BanderasApiFactory factory)
        : base(factory) { }

    private Task<HttpResponseMessage> CreateProjectAsync(string key, string name = "Web App") =>
        Client.PostAsJsonAsync(ProjectsRoute, new { key, name }, JsonOptions);

    private Task<HttpResponseMessage> CreateEnvironmentAsync(
        string project,
        string key,
        string name = "QA",
        bool isProduction = false
    ) =>
        Client.PostAsJsonAsync(
            $"{ProjectsRoute}/{project}/environments",
            new
            {
                key,
                name,
                isProduction,
            },
            JsonOptions
        );

    // ---------------------------------------------------------------- Projects

    [Fact]
    public async Task CreateProject_ValidRequest_Returns201WithLocationAsync()
    {
        HttpResponseMessage response = await CreateProjectAsync("web-app", "Web App");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldNotBeNull();
        response.Headers.Location!.AbsolutePath.ShouldBe("/api/v1/projects/web-app");

        ProjectResponse? body = await response.Content.ReadFromJsonAsync<ProjectResponse>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.Key.ShouldBe("web-app");
        body.Name.ShouldBe("Web App");
    }

    [Fact]
    public async Task CreateProject_CleansKeyAndNameBeforeStoringAsync()
    {
        HttpResponseMessage response = await CreateProjectAsync("  web-app ", " Web\u0007 App  ");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        ProjectResponse? body = await Client.GetFromJsonAsync<ProjectResponse>(
            $"{ProjectsRoute}/web-app",
            JsonOptions
        );
        body!.Name.ShouldBe("Web App");
    }

    [Theory]
    [InlineData("Web-App", "Web App", "Key")]
    [InlineData("-web", "Web App", "Key")]
    [InlineData("web.app", "Web App", "Key")]
    [InlineData("", "Web App", "Key")]
    [InlineData("web-app", "", "Name")]
    [InlineData("web-app", "   ", "Name")]
    public async Task CreateProject_InvalidRequest_Returns400Async(
        string key,
        string name,
        string field
    )
    {
        HttpResponseMessage response = await CreateProjectAsync(key, name);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain(field);
    }

    [Fact]
    public async Task CreateProject_KeyLongerThan50_Returns400Async()
    {
        HttpResponseMessage response = await CreateProjectAsync(new string('a', 51));

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain("Key");
    }

    [Fact]
    public async Task CreateProject_NameLongerThan200_Returns400Async()
    {
        HttpResponseMessage response = await CreateProjectAsync("web-app", new string('n', 201));

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain("Name");
    }

    [Fact]
    public async Task CreateProject_DuplicateKey_Returns409Async()
    {
        (await CreateProjectAsync("web-app")).StatusCode.ShouldBe(HttpStatusCode.Created);

        HttpResponseMessage response = await CreateProjectAsync("web-app", "Another Name");

        ProblemDetails problem = await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        problem.Detail.ShouldNotBeNull();
        problem.Detail!.ShouldContain("web-app", Case.Sensitive);
    }

    [Fact]
    public async Task CreateProject_DefaultKeyIsAlreadyTaken_Returns409Async()
    {
        HttpResponseMessage response = await CreateProjectAsync("default");

        await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ListProjects_ReturnsSeededDefaultAndCreatedProjectsOrderedByKeyAsync()
    {
        await CreateProjectAsync("zeta");
        await CreateProjectAsync("alpha");

        List<ProjectResponse>? projects = await Client.GetFromJsonAsync<List<ProjectResponse>>(
            ProjectsRoute,
            JsonOptions
        );

        projects.ShouldNotBeNull();
        projects!.Select(p => p.Key).ShouldBe(["alpha", "default", "zeta"]);
    }

    [Fact]
    public async Task GetProject_Existing_Returns200Async()
    {
        HttpResponseMessage response = await Client.GetAsync($"{ProjectsRoute}/default");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ProjectResponse? body = await response.Content.ReadFromJsonAsync<ProjectResponse>(
            JsonOptions
        );
        body!.Key.ShouldBe("default");
    }

    [Fact]
    public async Task GetProject_Unknown_Returns404Async()
    {
        HttpResponseMessage response = await Client.GetAsync($"{ProjectsRoute}/nope");

        await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Default")]
    [InlineData("has.dot")]
    [InlineData("-leading")]
    public async Task GetProject_InvalidRouteValue_Returns400Async(string project)
    {
        HttpResponseMessage response = await Client.GetAsync($"{ProjectsRoute}/{project}");

        await ReadProblemDetailsAsync(response, HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------ Environments

    [Fact]
    public async Task ListEnvironments_DefaultProject_HasTheThreeSeededEnvironmentsAsync()
    {
        List<EnvironmentResponse>? environments = await Client.GetFromJsonAsync<
            List<EnvironmentResponse>
        >($"{ProjectsRoute}/default/environments", JsonOptions);

        environments.ShouldNotBeNull();
        environments!
            .Select(e => (e.Key, e.IsProduction))
            .ShouldBe(
                [("development", false), ("staging", false), ("production", true)],
                ignoreOrder: true
            );
    }

    [Fact]
    public async Task CreateEnvironment_ValidRequest_Returns201Async()
    {
        await CreateProjectAsync("web-app");

        HttpResponseMessage response = await CreateEnvironmentAsync(
            "web-app",
            "production-eu",
            " Production EU ",
            isProduction: true
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        EnvironmentResponse? body = await response.Content.ReadFromJsonAsync<EnvironmentResponse>(
            JsonOptions
        );
        body!.Key.ShouldBe("production-eu");
        body.Name.ShouldBe("Production EU");
        body.IsProduction.ShouldBeTrue();

        List<EnvironmentResponse>? environments = await Client.GetFromJsonAsync<
            List<EnvironmentResponse>
        >($"{ProjectsRoute}/web-app/environments", JsonOptions);
        environments!.Select(e => e.Key).ShouldBe(["production-eu"]);
    }

    [Fact]
    public async Task CreateEnvironment_SameKeyInAnotherProject_Returns201Async()
    {
        await CreateProjectAsync("web-app");

        HttpResponseMessage response = await CreateEnvironmentAsync("web-app", "staging");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task CreateEnvironment_DuplicateKeyInSameProject_Returns409Async()
    {
        HttpResponseMessage response = await CreateEnvironmentAsync("default", "staging");

        ProblemDetails problem = await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        problem.Detail!.ShouldContain("staging", Case.Sensitive);
    }

    [Theory]
    [InlineData("QA", "QA", "Key")]
    [InlineData("qa_env", "QA", "Key")]
    [InlineData("qa", "", "Name")]
    public async Task CreateEnvironment_InvalidRequest_Returns400Async(
        string key,
        string name,
        string field
    )
    {
        HttpResponseMessage response = await CreateEnvironmentAsync("default", key, name);

        ValidationProblemDetails problem = await ReadValidationProblemDetailsAsync(response);
        problem.Errors.Keys.ShouldContain(field);
    }

    [Fact]
    public async Task CreateEnvironment_UnknownProject_Returns404Async()
    {
        HttpResponseMessage response = await CreateEnvironmentAsync("nope", "qa");

        await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ListEnvironments_UnknownProject_Returns404Async()
    {
        HttpResponseMessage response = await Client.GetAsync($"{ProjectsRoute}/nope/environments");

        await ReadProblemDetailsAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EnvironmentRoutes_InvalidProjectRouteValue_Return400Async()
    {
        (await Client.GetAsync($"{ProjectsRoute}/Bad.Key/environments")).StatusCode.ShouldBe(
            HttpStatusCode.BadRequest
        );
        (await CreateEnvironmentAsync("Bad.Key", "qa")).StatusCode.ShouldBe(
            HttpStatusCode.BadRequest
        );
    }

    [Theory]
    [InlineData("GET", "/api/flags?environment=Development")]
    [InlineData("GET", "/api/flags/dark-mode?environment=Development")]
    [InlineData("POST", "/api/flags")]
    [InlineData("POST", "/api/flags/health")]
    [InlineData("POST", "/api/evaluate")]
    public async Task OldRoutes_AreGoneAsync(string method, string route)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), route)
        {
            Content = method == "POST" ? JsonContent.Create(new { }) : null,
        };

        HttpResponseMessage response = await Client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateProject_UnknownField_Returns400Async()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            ProjectsRoute,
            new
            {
                key = "web-app",
                name = "Web App",
                owner = "someone",
            },
            JsonOptions
        );

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("$.owner");
    }

    [Fact]
    public async Task CreateEnvironment_UnknownField_Returns400Async()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            $"{ProjectsRoute}/default/environments",
            new
            {
                key = "qa",
                name = "QA",
                isProduction = false,
                region = "eu",
            },
            JsonOptions
        );

        ValidationProblemDetails body = await ReadValidationProblemDetailsAsync(response);
        body.Errors.Keys.ShouldContain("$.region");
    }
}
