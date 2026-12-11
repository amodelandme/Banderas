using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Banderas.Tests.Integration.Fixtures;

/// <summary>Generates the published OpenAPI documents in process, without an HTTP request.</summary>
internal static class OpenApiDocuments
{
    /// <summary>The <c>v1</c> document, serialized as OpenAPI 3.1 JSON, as <c>/openapi/v1.json</c> serves it.</summary>
    public static async Task<string> V1JsonAsync(IServiceProvider services)
    {
        IOpenApiDocumentProvider provider =
            services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        OpenApiDocument document = await provider.GetOpenApiDocumentAsync();
        return await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1);
    }
}
