using Banderas.Tests.Integration.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

/// <summary>
/// The audit log is append-only in the database too (#125): raw SQL can't rewrite history, because a row
/// trigger refuses every UPDATE and DELETE. <c>TRUNCATE</c>, the deliberate purge, still works.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class AuditAppendOnlyTests : IntegrationTestBase
{
    public AuditAppendOnlyTests(BanderasApiFactory factory)
        : base(factory) { }

    [Theory]
    [InlineData("""UPDATE audit_entries SET "ActorName" = 'Someone else'""", "UPDATE")]
    [InlineData("DELETE FROM audit_entries", "DELETE")]
    public async Task RawSql_CannotChangeAnEntryAsync(string sql, string operation)
    {
        await AddEntryAsync();
        using RepositoryScope scope = new(Factory.Services);

        PostgresException error = await Should.ThrowAsync<PostgresException>(() =>
            scope.DbContext.Database.ExecuteSqlRawAsync(sql)
        );

        error.MessageText.ShouldBe($"audit_entries is append-only: {operation} is not allowed");
        (await CountAsync(scope)).ShouldBe(1);
    }

    [Fact]
    public async Task Truncate_PurgesTheLogAsync()
    {
        await AddEntryAsync();
        using RepositoryScope scope = new(Factory.Services);

        await scope.DbContext.Database.ExecuteSqlRawAsync("TRUNCATE audit_entries");

        (await CountAsync(scope)).ShouldBe(0);
    }

    private async Task AddEntryAsync() =>
        (
            await Client.PostAsync(
                "/api/v1/projects",
                System.Net.Http.Json.JsonContent.Create(new { key = "logged", name = "Logged" })
            )
        ).EnsureSuccessStatusCode();

    private static Task<int> CountAsync(RepositoryScope scope) =>
        scope
            .DbContext.Database.SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM audit_entries"
            )
            .SingleAsync();
}
