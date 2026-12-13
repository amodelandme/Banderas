using Banderas.Api.Infrastructure.Http;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Banderas.Tests.Infrastructure.Http;

public sealed class TrustedProxyOptionsValidatorTests
{
    private readonly TrustedProxyOptionsValidator _validator = new();

    [Fact]
    public void Validate_AddressesAndCidrNetworks_Succeed()
    {
        TrustedProxyOptions options = new()
        {
            KnownProxies = ["10.0.0.4", "2001:db8::1"],
            KnownNetworks = ["10.0.0.0/24", "2001:db8::/32"],
        };

        ValidateOptionsResult result = _validator.Validate(null, options);

        result.Succeeded.ShouldBeTrue(result.FailureMessage);
    }

    [Fact]
    public void Validate_NoProxies_Succeeds()
    {
        _validator.Validate(null, new TrustedProxyOptions()).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_ValuesThatDoNotParse_NameEachOne()
    {
        TrustedProxyOptions options = new()
        {
            KnownProxies = ["proxy.internal"],
            KnownNetworks = ["10.0.0.0"],
        };

        ValidateOptionsResult result = _validator.Validate(null, options);

        result.Failures.ShouldBe([
            "ForwardedHeaders:KnownProxies: 'proxy.internal' isn't an IP address.",
            "ForwardedHeaders:KnownNetworks: '10.0.0.0' isn't a network in CIDR notation.",
        ]);
    }
}
