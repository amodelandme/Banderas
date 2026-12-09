using Azure.Identity;
using Banderas.Api.Extensions;
using Banderas.Api.OpenApi;
using Banderas.Application;
using Banderas.Infrastructure;
using Banderas.Infrastructure.Seeding;
using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

string? keyVaultUri = builder.Configuration["Azure:KeyVaultUri"];

if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());
}

builder
    .Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter()
        );

        // A body the parser rejects gives a generic message under the field's path ("$.salt"). The
        // parser's own message names internal .NET types (input security model §6).
        options.AllowInputFormatterExceptionMessages = false;
    });

builder.Services.AddOpenApi(options =>
{
    options.AddSchemaTransformer<EnumSchemaTransformer>();
    options.AddDocumentTransformer<ApiInfoTransformer>();
    options.AddDocumentTransformer<RolloutSchemaTransformer>();
});

builder.Services.AddApplicationInsightsTelemetry();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

// Must be first — wraps the entire pipeline
app.UseMiddleware<Banderas.Api.Middleware.GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();

    // Redirect root to Scalar UI for development convenience
    app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

if (app.Environment.IsDevelopment())
{
    await app.MigrateAsync();

    using IServiceScope scope = app.Services.CreateScope();
    DatabaseSeeder seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    bool reset = Environment.GetEnvironmentVariable("SEED_RESET") == "true";
    await seeder.SeedAsync(reset);
}

app.Run();
