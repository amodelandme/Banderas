using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Banderas.Tests.Architecture;

/// <summary>
/// Rule 3 (no endpoint returns a <c>Banderas.Domain</c> type) for every endpoint the running app maps,
/// controller actions and Minimal API handlers alike. <see cref="ArchitectureTests"/> checks controllers
/// from the compiled classes, but a Minimal API handler is a lambda registered at startup, so only the
/// running app knows it is an endpoint. Starts the app in memory in the <c>Testing</c> environment, which
/// opens no database connection at startup.
/// </summary>
public sealed class EndpointReturnTypeTests
{
    private const string DomainNamespace = "Banderas.Domain";

    [Fact]
    public void Endpoints_DoNotReturnDomainTypes()
    {
        using WebApplicationFactory<Program> factory = InMemoryApp.Create();

        IReadOnlyList<Endpoint> endpoints =
        [
            .. factory
                .Services.GetRequiredService<EndpointDataSource>()
                .Endpoints.Where(e => e is RouteEndpoint),
        ];

        // Guards the check below against passing on nothing.
        endpoints.ShouldNotBeEmpty();

        // An endpoint with no handler method can't be checked: say so rather than skip it. A new kind is
        // added here on purpose. The health probes are middleware that write only "Healthy" or "Unhealthy".
        string[] uncheckable =
        [
            .. endpoints
                .Where(e => Handler(e) is null && !HealthProbeRoutes.Contains(RawText(e)))
                .Select(Describe),
        ];
        uncheckable.ShouldBeEmpty("these endpoints have no handler method to check");

        string[] offenders =
        [
            .. endpoints
                .Where(e => Handler(e) is not null && MentionsDomainType(Handler(e)!.ReturnType))
                .Select(e => $"{Describe(e)} returns {Handler(e)!.ReturnType}"),
        ];
        offenders.ShouldBeEmpty("endpoints speak only in DTOs");
    }

    private static readonly string[] HealthProbeRoutes = ["/health/live", "/health/ready"];

    private static string? RawText(Endpoint endpoint) =>
        (endpoint as RouteEndpoint)?.RoutePattern.RawText;

    /// <summary>The method that handles the endpoint: the controller action, or the Minimal API handler.</summary>
    private static MethodInfo? Handler(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.MethodInfo
        ?? endpoint.Metadata.GetMetadata<MethodInfo>();

    private static string Describe(Endpoint endpoint) =>
        endpoint is RouteEndpoint route
            ? $"{route.RoutePattern.RawText} ({endpoint.DisplayName})"
            : endpoint.DisplayName ?? "(unnamed endpoint)";

    /// <summary>Whether the type, its element type or any generic argument at any depth is a Domain type.</summary>
    private static bool MentionsDomainType(Type type) =>
        IsDomain(type)
        || (type.HasElementType && MentionsDomainType(type.GetElementType()!))
        || (type.IsGenericType && type.GetGenericArguments().Any(MentionsDomainType));

    private static bool IsDomain(Type type) =>
        type.Namespace is { } ns
        && (
            ns == DomainNamespace || ns.StartsWith(DomainNamespace + ".", StringComparison.Ordinal)
        );
}
