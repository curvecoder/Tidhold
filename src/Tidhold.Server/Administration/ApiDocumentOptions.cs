namespace Tidhold.Server.Administration;

/// <summary>The OpenAPI document of the server, read by the security test suite (ADR 0014).</summary>
public sealed class ApiDocumentOptions
{
    public const string SectionName = "Tidhold:ApiDocument";

    /// <summary>
    /// Publishes the document at <c>/api/admin/openapi.json</c>, behind the administration checks. Off by default: it is
    /// meant for test instances, and off it costs nothing.
    /// </summary>
    public bool Enabled { get; set; }
}
