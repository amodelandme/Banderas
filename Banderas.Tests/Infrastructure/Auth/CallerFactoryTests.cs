using System.Security.Claims;
using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Shared;
using Shouldly;

namespace Banderas.Tests.Infrastructure.Auth;

public sealed class CallerFactoryTests
{
    // Entra ID's claim names, which differ from the defaults (roles, sub), so a test that passes proves the
    // configured names are read rather than hard-coded ones.
    private static readonly JwtAuthenticationOptions EntraOptions = new()
    {
        RoleClaim = "roles",
        UserIdClaim = "oid",
    };

    [Fact]
    public void FromPrincipal_ReadsTheConfiguredClaims()
    {
        ClaimsPrincipal user = Principal(
            ("oid", "u-123"),
            ("name", "Ada Lovelace"),
            ("roles", "Editor")
        );

        Caller? caller = CallerFactory.FromPrincipal(user, EntraOptions);

        caller.ShouldBe(new Caller("u-123", "Ada Lovelace", Role.Editor));
    }

    [Fact]
    public void FromPrincipal_SeveralRoles_TakesTheHighest()
    {
        ClaimsPrincipal user = Principal(
            ("oid", "u-1"),
            ("name", "Ada"),
            ("roles", "Viewer"),
            ("roles", "Admin"),
            ("roles", "Editor")
        );

        CallerFactory.FromPrincipal(user, EntraOptions)!.Role.ShouldBe(Role.Admin);
    }

    [Fact]
    public void FromPrincipal_NoNameClaim_UsesTheUserId()
    {
        // dotnet user-jwts sends unique_name, not name.
        ClaimsPrincipal user = Principal(
            ("oid", "u-1"),
            ("unique_name", "ada"),
            ("roles", "Viewer")
        );

        CallerFactory.FromPrincipal(user, EntraOptions)!.Name.ShouldBe("u-1");
    }

    [Theory]
    [InlineData("sub")] // the default claim, not the configured one
    [InlineData("oid", "")]
    [InlineData("oid", "   ")] // nothing left once cleaned: no one to record in the audit log
    [InlineData("oid", "\u0007\u0001")]
    public void FromPrincipal_NoUserId_ReturnsNull(string claim, string value = "u-1")
    {
        ClaimsPrincipal user = Principal((claim, value), ("roles", "Admin"));

        CallerFactory.FromPrincipal(user, EntraOptions).ShouldBeNull();
    }

    [Theory]
    [InlineData("role", "Admin")] // the default claim, not the configured one
    [InlineData("roles", "admin")] // role names are exact
    [InlineData("roles", "Owner")]
    public void FromPrincipal_NoKnownRole_ReturnsNull(string claim, string value)
    {
        ClaimsPrincipal user = Principal(("oid", "u-1"), (claim, value));

        CallerFactory.FromPrincipal(user, EntraOptions).ShouldBeNull();
    }

    [Fact]
    public void FromPrincipal_Anonymous_ReturnsNull()
    {
        ClaimsPrincipal anonymous = new(new ClaimsIdentity());

        CallerFactory.FromPrincipal(anonymous, EntraOptions).ShouldBeNull();
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity([.. claims.Select(c => new Claim(c.Type, c.Value))], "Test"));
}
