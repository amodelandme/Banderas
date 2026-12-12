using Banderas.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Banderas.Tests.Architecture;

/// <summary>
/// The app started in memory in the <c>Testing</c> environment, for rules only the running app can answer
/// (its endpoints and their metadata). Opens no database connection at startup, and maps no Development-only
/// endpoint (OpenAPI, Scalar).
/// </summary>
internal static class InMemoryApp
{
    public static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder
                .UseEnvironment("Testing")
                .UseSetting("Azure:KeyVaultUri", "")
                .UseTestAuthentication()
        );
}
