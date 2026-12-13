using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Integration.Fixtures;

public abstract class IntegrationTestBase : IAsyncLifetime
{
    /// <summary>
    /// A client signed in as an Admin, who may do anything, so a test that isn't about permissions isn't
    /// limited by them. Tests about roles or tokens use <see cref="CreateAnonymousClient"/>.
    /// </summary>
    protected HttpClient Client { get; }

    protected static JsonSerializerOptions JsonOptions { get; } =
        new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };

    private readonly BanderasApiFactory _factory;

    /// <summary>The shared factory, for tests that need a <see cref="RepositoryScope"/>.</summary>
    protected BanderasApiFactory Factory => _factory;

    protected IntegrationTestBase(BanderasApiFactory factory)
    {
        _factory = factory;
        Client = CreateAnonymousClient().AsAdmin();
    }

    /// <summary>
    /// A client that sends no token: add one with <see cref="TestAuthentication.WithToken"/> or the
    /// <c>AsAdmin()</c> / <c>AsEditor()</c> / <c>AsViewer()</c> helpers. The caller disposes it.
    /// </summary>
    protected HttpClient CreateAnonymousClient() =>
        _factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            }
        );

    /// <summary>
    /// Creates an SDK Key as an Admin and returns its full text, the only time the API shows it. Each
    /// Environment allows two active keys of a kind; every test starts with none.
    /// </summary>
    protected async Task<string> CreateSdkKeyAsync(
        string environment,
        string project = "default",
        string kind = "Server"
    )
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            $"/api/v1/projects/{project}/environments/{environment}/keys",
            new { kind }
        );
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        using JsonDocument body = await ReadRawJsonAsync(response);
        return body.RootElement.GetProperty("key").GetString()!;
    }

    /// <summary>
    /// A client that sends a new SDK Key for <paramref name="environment"/>, as an application calls the
    /// evaluate route. The caller disposes it.
    /// </summary>
    protected async Task<HttpClient> CreateSdkKeyClientAsync(
        string environment,
        string project = "default",
        string kind = "Server"
    ) => CreateAnonymousClient().WithToken(await CreateSdkKeyAsync(environment, project, kind));

    public async Task InitializeAsync()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        BanderasDbContext dbContext = scope.ServiceProvider.GetRequiredService<BanderasDbContext>();
        // TRUNCATE, because the audit log's append-only trigger refuses DELETE; row triggers don't fire on it.
        await dbContext.Database.ExecuteSqlRawAsync(
            "TRUNCATE audit_entries; DELETE FROM sdk_keys; DELETE FROM environment_configs; DELETE FROM flag_definitions;"
        );

        // Keep only the seeded default Project and its three Environments.
        await dbContext.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM environments e USING projects p
            WHERE e."ProjectId" = p."Id"
              AND (p."Key" <> 'default' OR e."Key" NOT IN ('development', 'staging', 'production'));
            DELETE FROM projects WHERE "Key" <> 'default';
            """
        );
    }

    public Task DisposeAsync() => Task.CompletedTask;

    protected static void AssertProblemContentType(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType.ShouldNotBeNull();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    /// <summary>
    /// Asserts an error response field by field on the raw JSON: its status, the problem content type, the
    /// members in order (<c>type</c>, <c>title</c>, <c>status</c>, <c>detail</c>, <c>instance</c>, then
    /// <paramref name="extensions"/>, so a member the writer adds fails it) and the standard members' values.
    /// Returns the body, for the test to assert its extensions.
    /// </summary>
    protected static async Task<JsonDocument> AssertProblemBodyAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string type,
        string title,
        string detail,
        string instance,
        params string[] extensions
    )
    {
        response.StatusCode.ShouldBe(status);
        AssertProblemContentType(response);

        JsonDocument body = await ReadRawJsonAsync(response);
        JsonElement root = body.RootElement;
        root.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["type", "title", "status", "detail", "instance", .. extensions]);
        root.GetProperty("type").GetString().ShouldBe(type);
        root.GetProperty("title").GetString().ShouldBe(title);
        root.GetProperty("status").GetInt32().ShouldBe((int)status);
        root.GetProperty("detail").GetString().ShouldBe(detail);
        root.GetProperty("instance").GetString().ShouldBe(instance);
        return body;
    }

    protected static async Task<JsonDocument> ReadRawJsonAsync(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }

    protected async Task<ProblemDetails> ReadProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus
    )
    {
        AssertProblemContentType(response);

        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;
        root.TryGetProperty("type", out _).ShouldBeTrue("ProblemDetails must contain 'type'");
        root.TryGetProperty("title", out _).ShouldBeTrue("ProblemDetails must contain 'title'");
        root.TryGetProperty("status", out _).ShouldBeTrue("ProblemDetails must contain 'status'");
        root.TryGetProperty("detail", out _).ShouldBeTrue("ProblemDetails must contain 'detail'");

        ProblemDetails? body = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            JsonOptions
        );
        body.ShouldNotBeNull();
        body!.Status.ShouldBe((int)expectedStatus);
        return body;
    }

    protected async Task<ValidationProblemDetails> ReadValidationProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus = HttpStatusCode.BadRequest
    )
    {
        AssertProblemContentType(response);

        using JsonDocument doc = await ReadRawJsonAsync(response);
        JsonElement root = doc.RootElement;
        root.TryGetProperty("errors", out _)
            .ShouldBeTrue("ValidationProblemDetails must contain 'errors'");

        ValidationProblemDetails? body =
            await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
        body.ShouldNotBeNull();
        body!.Status.ShouldBe((int)expectedStatus);
        return body;
    }
}
