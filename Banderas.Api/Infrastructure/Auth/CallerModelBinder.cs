using Banderas.Api.Shared;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// Binds an action's <see cref="Caller"/> parameter from the signed-in user, as MVC binds a
/// <see cref="CancellationToken"/>: not from the request body, and absent from the OpenAPI document.
/// </summary>
internal sealed class CallerModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        HttpContext http = bindingContext.HttpContext;
        JwtAuthenticationOptions options = http
            .RequestServices.GetRequiredService<IOptions<JwtAuthenticationOptions>>()
            .Value;

        // The route's role policy builds the same Caller to authorize the request, so a request that got
        // here has one. Reaching this throw means a route lost its policy: fail with a 500, never act anonymously.
        Caller caller =
            CallerFactory.FromPrincipal(http.User, options)
            ?? throw new InvalidOperationException(
                $"No caller on {http.Request.Method} {http.Request.Path}: the action takes a Caller but its "
                    + $"route lacks a role policy such as {AuthPolicies.AtLeastViewer}."
            );

        bindingContext.Result = ModelBindingResult.Success(caller);
        return Task.CompletedTask;
    }
}

/// <summary>Selects <see cref="CallerModelBinder"/> for every <see cref="Caller"/> parameter.</summary>
internal sealed class CallerModelBinderProvider : IModelBinderProvider
{
    private static readonly CallerModelBinder Binder = new();

    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.ModelType == typeof(Caller) ? Binder : null;
}
