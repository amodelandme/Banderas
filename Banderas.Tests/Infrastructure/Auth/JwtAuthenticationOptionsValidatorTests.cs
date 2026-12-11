using Banderas.Api.Infrastructure.Auth;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Banderas.Tests.Infrastructure.Auth;

public sealed class JwtAuthenticationOptionsValidatorTests
{
    private static readonly JwtAuthenticationOptions Entra = new()
    {
        Authority = "https://login.microsoftonline.com/tenant-id/v2.0",
        Audience = "api://banderas",
    };

    [Fact]
    public void Validate_AuthorityAndAudience_Succeeds()
    {
        Validate(Entra, isDevelopment: false).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, "api://banderas", "Authentication:Authority")]
    [InlineData("", "api://banderas", "Authentication:Authority")]
    [InlineData("login.example.com", "api://banderas", "Authentication:Authority")]
    [InlineData("http://login.example.com", "api://banderas", "Authentication:Authority")]
    [InlineData("https://login.example.com", null, "Authentication:Audience")]
    [InlineData("https://login.example.com", " ", "Authentication:Audience")]
    public void Validate_OutsideDevelopment_RequiresAnHttpsAuthorityAndAnAudience(
        string? authority,
        string? audience,
        string named
    )
    {
        ValidateOptionsResult result = Validate(
            new() { Authority = authority, Audience = audience },
            isDevelopment: false
        );

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain(named, Case.Sensitive);
    }

    [Fact]
    public void Validate_InDevelopment_AllowsUserJwtsInsteadOfAnAuthority()
    {
        // dotnet user-jwts configures the issuer and signing keys under Authentication:Schemes:Bearer.
        Validate(new(), isDevelopment: true).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "sub", "Authentication:RoleClaim")]
    [InlineData("roles", " ", "Authentication:UserIdClaim")]
    public void Validate_EmptyClaimName_Fails(string roleClaim, string userIdClaim, string named)
    {
        foreach (bool isDevelopment in new[] { true, false })
        {
            ValidateOptionsResult result = Validate(
                new()
                {
                    Authority = Entra.Authority,
                    Audience = Entra.Audience,
                    RoleClaim = roleClaim,
                    UserIdClaim = userIdClaim,
                },
                isDevelopment
            );

            result.Failed.ShouldBeTrue();
            result.FailureMessage.ShouldContain(named, Case.Sensitive);
        }
    }

    private static ValidateOptionsResult Validate(
        JwtAuthenticationOptions options,
        bool isDevelopment
    ) => new JwtAuthenticationOptionsValidator(isDevelopment).Validate(name: null, options);
}
