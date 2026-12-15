using Azure.Identity;
using Banderas.Api.Features.Audit;
using Banderas.Api.Features.Flags;
using Banderas.Api.Features.HealthAnalysis;
using Banderas.Api.Features.Projects;
using Banderas.Api.Features.RemoteEvaluation;
using Banderas.Api.Features.SdkKeys;
using Banderas.Api.Infrastructure.Auth;
using Banderas.Api.Infrastructure.Http;
using Banderas.Api.Infrastructure.Http.OpenApi;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Infrastructure.Persistence.Seeding;
using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

string? keyVaultUri = builder.Configuration["Azure:KeyVaultUri"];

if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());
}

builder.Services.AddHttp();
builder.Services.AddJwtAuthentication(builder.Environment);
builder.Services.AddSdkKeyAuthentication();
builder.Services.AddApplicationInsightsTelemetry();
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddProjectsFeature();
builder.Services.AddFlagsFeature();
builder.Services.AddAuditFeature();
builder.Services.AddSdkKeysFeature();
builder.Services.AddRemoteEvaluationFeature(builder.Environment);
builder.Services.AddHealthAnalysisFeature(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

// Must be first: it wraps the entire pipeline.
app.UseExceptionHandler(ExceptionHandling.CreateOptions());

// An error response with no body yet (routing's 404 and 405) gets a ProblemDetails on the way out (KI-011).
app.UseProblemStatusCodePages();

// Before anything reads the client IP or scheme: HTTPS redirection, and the rate limiter's no-credential allowance.
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    // Development only, so anonymous: the fallback policy would otherwise require a token to read the docs.
    app.MapOpenApi().AllowAnonymous();
    // Opens Scalar's auth panel on the bearer scheme: paste a token from `dotnet user-jwts create`.
    app.MapScalarApiReference(options =>
            options.AddPreferredSecuritySchemes([BearerSecurityTransformer.SchemeName])
        )
        .AllowAnonymous();

    // Redirect root to Scalar UI for development convenience
    app.MapGet("/", () => Results.Redirect("/scalar/v1"))
        .ExcludeFromDescription()
        .AllowAnonymous();
}

app.UseHttpsRedirection();

// Before authentication: it answers a browser's preflight itself, and a preflight carries no credential.
app.UseCors();
app.UseAuthentication();

// The route's own scheme (evaluate's SDK Key), so the rate limiter knows who is calling.
app.UseRouteAuthentication();

// Before authorization: a request without a valid credential still spends its client IP's budget.
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapHealthProbes();

if (app.Environment.IsDevelopment())
{
    await app.MigrateAsync();

    using IServiceScope scope = app.Services.CreateScope();
    DatabaseSeeder seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    bool reset = Environment.GetEnvironmentVariable("SEED_RESET") == "true";
    await seeder.SeedAsync(reset);
}

app.Run();
