using System.Net.Http.Json;
using System.Text;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

/// <summary>
/// What the exception handling pipeline logs (#130). Since .NET 10, <c>UseExceptionHandler</c> logs an
/// exception its fallback answers unless told not to, so a 500 could be logged twice.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ExceptionLoggingTests : IntegrationTestBase
{
    private const string FlagsRoute = "/api/v1/projects/default/flags";
    private const string HealthRoute = "/api/v1/projects/default/health-analysis";

    public ExceptionLoggingTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    public async Task UnknownException_IsLoggedOnceAtErrorAsync()
    {
        RecordingLoggerProvider logs = new();
        InvalidOperationException thrown = new("Secret internal detail.");
        using HttpClient client = Factory.CreateClientWithThrowingAiFlagAnalyzer(logs, thrown);
        (
            await client.PostAsync(
                FlagsRoute,
                new StringContent(
                    """{"key":"dark-mode","name":"dark-mode","variations":[{"key":"off","kind":"Boolean","value":"false"},{"key":"on","kind":"Boolean","value":"true"}]}""",
                    Encoding.UTF8,
                    "application/json"
                )
            )
        ).EnsureSuccessStatusCode();

        await client.PostAsJsonAsync(HealthRoute, new { });

        LogEntry entry = logs.Entries.Where(e => e.Level >= LogLevel.Error).ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Message.ShouldBe($"Unhandled exception on POST {HealthRoute}");
        entry.Exception.ShouldBeSameAs(thrown);
    }
}
