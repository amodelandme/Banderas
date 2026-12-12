using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Banderas.Tests.Architecture;

/// <summary>
/// Phase 3's "no endpoint is anonymous" rule (#122) for every endpoint the running app maps. A new endpoint
/// is covered without editing this class: it needs a credential unless it is added to
/// <see cref="AllowedAnonymous"/> on purpose.
/// </summary>
public sealed class AnonymousEndpointTests : IDisposable
{
    private const string EvaluateRoute =
        "api/v1/projects/{project}/environments/{environment}/flags/{key}/evaluate";

    /// <summary>
    /// The endpoints anyone may call. The evaluate route leaves this list in #126 (Phase 3, 4/6), when the
    /// SdkKey scheme replaces anonymous access. OpenAPI and Scalar are anonymous too, but mapped in
    /// Development only, so not here.
    /// </summary>
    private static readonly string[] AllowedAnonymous =
    [
        "/health/live",
        "/health/ready",
        EvaluateRoute,
    ];

    private readonly WebApplicationFactory<Program> _app = InMemoryApp.Create();

    [Fact]
    public void Endpoints_OnlyTheHealthProbesAndEvaluateAreAnonymous()
    {
        string[] anonymous =
        [
            .. Endpoints()
                .Where(IsAnonymous)
                .Select(e => e.RoutePattern.RawText!)
                .Order(StringComparer.Ordinal),
        ];

        anonymous.ShouldBe(AllowedAnonymous.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Endpoints_EveryOtherEndpointNamesARolePolicy()
    {
        // The fallback policy alone would accept any signed-in person, with or without a Banderas role.
        string[] offenders =
        [
            .. Endpoints()
                .Where(e => !IsAnonymous(e))
                .Where(e =>
                    !e
                        .Metadata.GetOrderedMetadata<IAuthorizeData>()
                        .Any(a => !string.IsNullOrEmpty(a.Policy))
                )
                .Select(e => $"{e.RoutePattern.RawText} ({e.DisplayName})"),
        ];

        offenders.ShouldBeEmpty("management endpoints need [Authorize(Policy = AuthPolicies.…)]");
    }

    [Fact]
    public void FallbackPolicy_RequiresASignedInUser()
    {
        // Covers an endpoint with no authorization metadata at all, such as a future Minimal API one.
        AuthorizationPolicy? fallback = _app
            .Services.GetRequiredService<IOptions<AuthorizationOptions>>()
            .Value.FallbackPolicy;

        fallback.ShouldNotBeNull();
        fallback.Requirements.ShouldContain(r => r is DenyAnonymousAuthorizationRequirement);
    }

    public void Dispose() => _app.Dispose();

    private RouteEndpoint[] Endpoints()
    {
        RouteEndpoint[] endpoints =
        [
            .. _app
                .Services.GetRequiredService<EndpointDataSource>()
                .Endpoints.OfType<RouteEndpoint>(),
        ];

        // Guards the checks above against passing on nothing.
        endpoints.ShouldNotBeEmpty();
        return endpoints;
    }

    private static bool IsAnonymous(Endpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<IAllowAnonymous>().Count > 0;
}
