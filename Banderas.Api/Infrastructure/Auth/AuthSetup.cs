using Banderas.Api.Shared;
using Banderas.Domain.ValueObjects;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Auth;

public static class AuthSetup
{
    /// <summary>
    /// People's authentication (ADR-0007, ADR-0008): JwtBearer configured by <c>Authentication:Authority</c>
    /// and <c>Audience</c>, so any OIDC provider works. A fallback policy requires a signed-in user on every
    /// endpoint without its own policy or <c>[AllowAnonymous]</c>, and its 401 and 403 are ProblemDetails
    /// (<see cref="ProblemAuthorizationResultHandler"/>). Also binds <see cref="Caller"/> action
    /// parameters (ADR-0012).
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IHostEnvironment environment
    )
    {
        services
            .AddOptions<JwtAuthenticationOptions>()
            .BindConfiguration(JwtAuthenticationOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtAuthenticationOptions>>(
            new JwtAuthenticationOptionsValidator(environment.IsDevelopment())
        );

        // AddJwtBearer also binds Authentication:Schemes:Bearer, where dotnet user-jwts writes the issuer,
        // audiences and (in user secrets) signing keys in Development. The settings below run after it.
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtAuthenticationOptions>>(
                (jwt, settings) => ConfigureJwtBearer(jwt, settings.Value)
            );

        services.AddAuthorization();

        // After AddAuthorization, whose default this replaces: the last registration wins.
        services.AddSingleton<
            IAuthorizationMiddlewareResultHandler,
            ProblemAuthorizationResultHandler
        >();
        services
            .AddOptions<AuthorizationOptions>()
            .Configure<IOptions<JwtAuthenticationOptions>>(
                (authorization, settings) => ConfigurePolicies(authorization, settings.Value)
            );

        services.Configure<MvcOptions>(mvc =>
        {
            mvc.ModelBinderProviders.Insert(0, new CallerModelBinderProvider());

            // Special, like CancellationToken: [ApiController] doesn't infer [FromBody] for it, and the
            // OpenAPI document doesn't list it as a parameter.
            mvc.ModelMetadataDetailsProviders.Add(
                new BindingSourceMetadataProvider(typeof(Caller), BindingSource.Special)
            );
        });

        return services;
    }

    /// <summary>
    /// Applications' authentication (ADR-0007, #126): the SdkKey scheme and the <see cref="AuthPolicies.SdkKey"/>
    /// policy the evaluate route names, which authenticates with that scheme alone and requires the key's
    /// Environment to be the route's. Call after <see cref="AddJwtAuthentication"/>, which registers the
    /// ProblemDetails 401 and 403 this scheme's failures share.
    /// </summary>
    public static IServiceCollection AddSdkKeyAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, SdkKeyAuthenticationHandler>(
                SdkKeyAuthentication.SchemeName,
                configureOptions: null
            );

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SdkKeyUsageGate>();
        services.AddSingleton<IAuthorizationHandler, SdkKeyScopeHandler>();
        services.Configure<AuthorizationOptions>(authorization =>
            authorization.AddPolicy(
                AuthPolicies.SdkKey,
                policy =>
                    policy
                        .AddAuthenticationSchemes(SdkKeyAuthentication.SchemeName)
                        .RequireAuthenticatedUser()
                        .AddRequirements(new SdkKeyScopeRequirement())
            )
        );

        return services;
    }

    private static void ConfigureJwtBearer(JwtBearerOptions jwt, JwtAuthenticationOptions settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.Authority))
        {
            jwt.Authority = settings.Authority;
        }

        if (!string.IsNullOrWhiteSpace(settings.Audience))
        {
            jwt.Audience = settings.Audience;
        }

        // Keep claim names as the provider sent them (sub, roles, oid), so the configured names match,
        // instead of .NET's remapping to long ClaimTypes URIs.
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters.RoleClaimType = settings.RoleClaim;
        jwt.TokenValidationParameters.NameClaimType = CallerFactory.NameClaim;

        // An SDK Key is never a JWT: skip it rather than fail validation (and log it) on every evaluate
        // request, where UseAuthentication runs this default scheme before the route's SdkKey policy. A
        // management route still answers it 401, as it does any request without a JWT.
        jwt.Events ??= new JwtBearerEvents();
        Func<MessageReceivedContext, Task> previous = jwt.Events.OnMessageReceived;
        jwt.Events.OnMessageReceived = context =>
        {
            if (
                SdkKeyAuthentication.BearerTokenOf(context.Request) is { } token
                && SdkKeySecret.HasKnownPrefix(token)
            )
            {
                context.NoResult();
                return Task.CompletedTask;
            }

            return previous(context);
        };
    }

    private static void ConfigurePolicies(
        AuthorizationOptions authorization,
        JwtAuthenticationOptions settings
    )
    {
        authorization.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();

        AddRolePolicy(authorization, settings, AuthPolicies.AtLeastViewer, Role.Viewer);
        AddRolePolicy(authorization, settings, AuthPolicies.AtLeastEditor, Role.Editor);
        AddRolePolicy(authorization, settings, AuthPolicies.Admin, Role.Admin);
    }

    /// <summary>
    /// A policy that requires a role of at least <paramref name="leastRole"/>. Built from the same
    /// <see cref="Caller"/> the action receives, so a token the policy accepts always binds one.
    /// </summary>
    private static void AddRolePolicy(
        AuthorizationOptions authorization,
        JwtAuthenticationOptions settings,
        string name,
        Role leastRole
    ) =>
        authorization.AddPolicy(
            name,
            policy =>
                policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context =>
                        CallerFactory.FromPrincipal(context.User, settings)?.IsAtLeast(leastRole)
                        == true
                    )
        );
}
