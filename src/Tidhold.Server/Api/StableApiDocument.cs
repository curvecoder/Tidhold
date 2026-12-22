using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Tidhold.Server.Api;

/// <summary>
/// The OpenAPI document of <c>/api/v1</c>: the routes open to tokens, with their <c>/api/v1</c> paths and the Bearer scheme
/// (ADR 0041). <c>docs/api/openapi-v1.json</c> holds the published copy, and a test fails when the served one breaks it.
/// </summary>
internal sealed class StableApiDocument
{
    private const string SchemeName = "bearer";
    private static readonly string ApiPrefix = "/api";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _json;

    /// <summary>Gives the generated document the paths and the security of the stable API.</summary>
    public static void Shape(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo
        {
            Title = "Tidhold API",
            Version = "1",
            Description = "Routes a personal API token may call. Send the token as Authorization: Bearer. Each route needs one right of the token.",
        };

        // The servers would name the host of the first request, and the published copy must be the same on every server.
        document.Servers = [];
        var paths = new OpenApiPaths();
        foreach (var (path, item) in document.Paths.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            paths.Add(ApiVersionPaths.Root.Value + path[ApiPrefix.Length..], item);
        }

        document.Paths = paths;
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>(StringComparer.Ordinal)
        {
            [SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = SchemeName,
                Description = "A personal API token created in the account screen, such as tdh_abcd..._efgh....",
            },
        };
        document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(SchemeName, document)] = [] }];
    }

    /// <summary>Serves the document, generated once: it changes only with the code.</summary>
    public async Task<IResult> WriteAsync(HttpContext context)
    {
        if (_json is null)
        {
            await _gate.WaitAsync(context.RequestAborted).ConfigureAwait(false);
            try
            {
                var provider = context.RequestServices.GetRequiredKeyedService<IOpenApiDocumentProvider>(ApiRegistration.DocumentName);
                var document = await provider.GetOpenApiDocumentAsync(context.RequestAborted).ConfigureAwait(false);
                _json ??= await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, context.RequestAborted).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        return TypedResults.Text(_json, "application/json");
    }
}
