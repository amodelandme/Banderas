using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The proxies whose <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> the API believes, from the
/// <c>ForwardedHeaders</c> section (#127). Loopback is always trusted. Anyone else can write those headers, so
/// believing them from an unknown address would let a client pick its own IP, and its own rate-limit bucket.
/// </summary>
public sealed class TrustedProxyOptions
{
    public const string SectionName = "ForwardedHeaders";

    /// <summary>Single proxy addresses, such as <c>10.0.0.4</c>.</summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>Proxy networks in CIDR notation, such as <c>10.0.0.0/24</c>.</summary>
    public string[] KnownNetworks { get; set; } = [];
}

/// <summary>Fails startup on an address or network that doesn't parse, rather than silently trusting less.</summary>
internal sealed class TrustedProxyOptionsValidator : IValidateOptions<TrustedProxyOptions>
{
    private const string Section = TrustedProxyOptions.SectionName;

    public ValidateOptionsResult Validate(string? name, TrustedProxyOptions options)
    {
        List<string> failures =
        [
            .. options
                .KnownProxies.Where(proxy => !IPAddress.TryParse(proxy, out _))
                .Select(proxy => $"{Section}:KnownProxies: '{proxy}' isn't an IP address."),
            .. options
                .KnownNetworks.Where(network => !System.Net.IPNetwork.TryParse(network, out _))
                .Select(network =>
                    $"{Section}:KnownNetworks: '{network}' isn't a network in CIDR notation."
                ),
        ];

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}

public static class ForwardedHeadersSetup
{
    /// <summary>
    /// Forwarded Headers from the configured known proxies only: the client IP the rate limiter partitions by, and
    /// the scheme HTTPS redirection sees, behind a TLS-terminating proxy. One hop: the address the nearest known
    /// proxy reports.
    /// </summary>
    public static IServiceCollection AddTrustedForwardedHeaders(this IServiceCollection services)
    {
        services
            .AddOptions<TrustedProxyOptions>()
            .BindConfiguration(TrustedProxyOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<
            IValidateOptions<TrustedProxyOptions>,
            TrustedProxyOptionsValidator
        >();

        services
            .AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<TrustedProxyOptions>>(
                (forwarded, trusted) =>
                {
                    forwarded.ForwardedHeaders =
                        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

                    // Added to the defaults, which trust loopback only.
                    foreach (string proxy in trusted.Value.KnownProxies)
                    {
                        forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
                    }

                    foreach (string network in trusted.Value.KnownNetworks)
                    {
                        forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                    }
                }
            );

        return services;
    }
}
