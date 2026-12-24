using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Tidhold.Server.Api;

/// <summary>
/// Adds to each route of the API documents the problems it can answer, in the <c>application/problem+json</c> shape of
/// RFC 9457. The generator only sees the success answers of routes that return <see cref="IResult"/>, and a client needs to
/// know the others to handle them (ADR 0054).
/// </summary>
internal sealed class ProblemResponses : IOpenApiOperationTransformer
{
    private const string SchemaName = "ProblemDetails";
    private const string MediaType = "application/problem+json";

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var document = context.Document ?? throw new InvalidOperationException("The OpenAPI generator gave no document to the operation transformer.");
        RegisterSchema(document);
        var description = context.Description;
        var signedIn = !description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any();
        var hasBody = description.ParameterDescriptions.Any(parameter => parameter.Source.Id is "Body" or "Form") || operation.RequestBody is not null;
        var namesAnObject = description.ParameterDescriptions.Any(parameter => string.Equals(parameter.Source.Id, "Path", StringComparison.Ordinal));

        operation.Responses ??= [];
        Add(operation, document, "400", "The request is not valid. errors names each field refused, when there are some.");
        if (signedIn)
        {
            Add(operation, document, "401", "No valid session or token came with the request.");
            Add(operation, document, "403", "The account, the token or the network of the request may not use this route.");
        }

        if (namesAnObject)
        {
            Add(operation, document, "404", "The object the path names does not exist or is not visible to the account.");
        }

        if (hasBody)
        {
            Add(operation, document, "413", "The request body is larger than the server accepts.");
        }

        Add(operation, document, "429", "Too many requests from this address or account. Retry-After says when to try again.");
        return Task.CompletedTask;
    }

    private static void Add(OpenApiOperation operation, OpenApiDocument document, string status, string text)
    {
        var responses = operation.Responses ?? throw new InvalidOperationException("The operation has no responses.");
        if (responses.ContainsKey(status))
        {
            return;
        }

        responses[status] = new OpenApiResponse
        {
            Description = text,
            Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
            {
                [MediaType] = new() { Schema = new OpenApiSchemaReference(SchemaName, document) },
            },
        };
    }

    private static void RegisterSchema(OpenApiDocument document)
    {
        if (document.Components?.Schemas?.ContainsKey(SchemaName) == true)
        {
            return;
        }

        document.AddComponent<IOpenApiSchema>(SchemaName, new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "A problem, as RFC 9457 describes it.",
            Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
            {
                ["type"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer },
                ["detail"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["instance"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["errors"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.Array, Items = new OpenApiSchema { Type = JsonSchemaType.String } },
                },
            },
        });
    }
}
