using System.Net.Http.Headers;
using System.Security.Cryptography;
using Banderas.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Banderas.Tests.Helpers;

/// <summary>
/// Makes a test host trust JWTs signed with a test key, and issues them per role. The host validates tokens
/// exactly as in production (issuer, audience, lifetime, signature); only the keys come from here instead of
/// the Authority's discovery document. Shared with the integration project, which links this file.
/// </summary>
public static class TestAuthentication
{
    public const string Issuer = "https://login.banderas.test/";
    public const string Audience = "api://banderas-tests";
    public const string UserId = "test-user";

    /// <summary>The claim names the API reads when none are configured (<c>sub</c> and <c>roles</c>).</summary>
    private static readonly JwtAuthenticationOptions Defaults = new();

    private static readonly SymmetricSecurityKey SigningKey = new(
        RandomNumberGenerator.GetBytes(32)
    );

    /// <summary>Configures the Authority and Audience, and trusts <see cref="SigningKey"/> without discovery.</summary>
    public static IWebHostBuilder UseTestAuthentication(this IWebHostBuilder builder) =>
        builder
            .UseSetting("Authentication:Authority", Issuer)
            .UseSetting("Authentication:Audience", Audience)
            .ConfigureTestServices(services =>
                // Configure, not PostConfigure: JwtBearer's own post-configure step only skips the discovery
                // download when Configuration is already set.
                services.Configure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options =>
                    {
                        options.Configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                        options.Configuration.SigningKeys.Add(SigningKey);
                    }
                )
            );

    /// <summary>
    /// A signed token. Each argument defaults to a valid value, so a test changes only the one it is about;
    /// a <c>null</c> role or user ID leaves that claim out.
    /// </summary>
    public static string CreateToken(
        string? role,
        string? userId = UserId,
        string? name = "Test User",
        DateTime? expires = null,
        string issuer = Issuer,
        string audience = Audience,
        SecurityKey? signingKey = null
    )
    {
        DateTime expiresAt = expires ?? DateTime.UtcNow.AddMinutes(10);
        Dictionary<string, object> claims = [];
        if (userId is not null)
        {
            claims[Defaults.UserIdClaim] = userId;
        }

        if (name is not null)
        {
            claims["name"] = name;
        }

        if (role is not null)
        {
            claims[Defaults.RoleClaim] = new[] { role };
        }

        return new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = issuer,
                Audience = audience,
                Claims = claims,
                IssuedAt = expiresAt.AddHours(-1),
                NotBefore = expiresAt.AddHours(-1),
                Expires = expiresAt,
                SigningCredentials = new SigningCredentials(
                    signingKey ?? SigningKey,
                    SecurityAlgorithms.HmacSha256
                ),
            }
        );
    }

    public static HttpClient AsAdmin(this HttpClient client) =>
        client.WithToken(CreateToken("Admin"));

    public static HttpClient AsEditor(this HttpClient client) =>
        client.WithToken(CreateToken("Editor"));

    public static HttpClient AsViewer(this HttpClient client) =>
        client.WithToken(CreateToken("Viewer"));

    /// <summary>Sends <paramref name="token"/> as the bearer token on every request; returns the client.</summary>
    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
