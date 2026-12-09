using System.Net;
using Banderas.Tests.Integration.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Http;

[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class ArchivedFlag409MiddlewareTests : IntegrationTestBase
{
    public ArchivedFlag409MiddlewareTests(BanderasApiFactory factory)
        : base(factory) { }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task FlagDomainException_Returns409ConflictProblemDetailsAsync()
    {
        // Arrange — test-only endpoint registered in BanderasApiFactory
        //   throws FlagDomainException("Test flag 'test-flag' is archived and cannot be modified.")

        // Act
        HttpResponseMessage response = await Client.GetAsync("/test/throw-domain-exception");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ProblemDetails body = await ReadProblemDetailsAsync(response, HttpStatusCode.Conflict);
        body.Title.ShouldBe("Conflict");
        body.Detail.ShouldNotBeNull().ShouldContain("test-flag", Case.Sensitive);
        body.Detail.ShouldContain("archived and cannot be modified", Case.Sensitive);
    }
}
