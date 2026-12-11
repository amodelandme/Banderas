using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// Fails startup on a missing or unusable <c>Authentication</c> section, rather than starting an API that
/// answers every request with 401. Development may leave the Authority out: <c>dotnet user-jwts</c>
/// configures the issuer and signing keys under <c>Authentication:Schemes:Bearer</c> instead.
/// </summary>
internal sealed class JwtAuthenticationOptionsValidator(bool isDevelopment)
    : IValidateOptions<JwtAuthenticationOptions>
{
    private const string Section = JwtAuthenticationOptions.SectionName;

    public ValidateOptionsResult Validate(string? name, JwtAuthenticationOptions options)
    {
        List<string> failures = [];

        if (string.IsNullOrWhiteSpace(options.RoleClaim))
        {
            failures.Add($"{Section}:RoleClaim must name the claim that holds the role.");
        }

        if (string.IsNullOrWhiteSpace(options.UserIdClaim))
        {
            failures.Add($"{Section}:UserIdClaim must name the claim that identifies the person.");
        }

        if (!isDevelopment)
        {
            // JwtBearer downloads the signing keys from the Authority, and only over HTTPS by default.
            if (
                !Uri.TryCreate(options.Authority, UriKind.Absolute, out Uri? authority)
                || authority.Scheme != Uri.UriSchemeHttps
            )
            {
                failures.Add(
                    $"{Section}:Authority must be the identity provider's HTTPS issuer URL."
                );
            }

            if (string.IsNullOrWhiteSpace(options.Audience))
            {
                failures.Add(
                    $"{Section}:Audience must be the audience the API's tokens are issued for."
                );
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
