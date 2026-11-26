using System.Globalization;
using System.Text.Json;
using Json.Schema;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The email provider's published API description — a pinned copy of Resend's OpenAPI document under
/// <c>stubs/resend/contract</c> — against which the stub's answers and this service's requests are checked. A body is
/// checked strictly at its top level: a property the contract does not name fails. The document describes no error
/// bodies; those are checked against the provider's documented error shape (<see cref="ErrorNames"/>).
/// </summary>
public static class ResendContract
{
    private static readonly Uri DocumentUri = new("https://contract.stub.invalid/resend.json");
    private static readonly Lazy<(JsonElement Document, BuildOptions Options)> Contract = new(Load);

    /// <summary>
    /// The error names the provider documents (resend.com/docs/api-reference/errors). An error body is exactly
    /// <c>statusCode</c>, <c>name</c> and <c>message</c>.
    /// </summary>
    public static IReadOnlySet<string> ErrorNames { get; } = new HashSet<string>
    {
        "invalid_idempotency_key", "validation_error", "missing_api_key", "restricted_api_key", "email_above_quota",
        "invalid_permission", "suspended_api_key", "not_found", "method_not_allowed", "concurrent_idempotent_requests",
        "forge_not_enabled", "invalid_idempotent_request", "resource_locked", "forge_unavailable", "invalid_attachment",
        "invalid_parameter", "missing_required_field", "missing_required_parameter", "return_path_unavailable",
        "daily_quota_exceeded", "monthly_quota_exceeded", "rate_limit_exceeded", "application_error", "dns_lookup_failed",
        "service_unavailable",
    };

    /// <summary>Whether the contract has an operation with this id (<c>emails/send</c>, <c>templates/get</c>, …).</summary>
    public static bool HasOperation(string operationId) => FindOperation(operationId) is not null;

    /// <summary>What does not comply in a response body of an operation with a status; empty when it complies.</summary>
    public static IReadOnlyList<string> CheckResponse(string operationId, int status, JsonElement body) =>
        Check(SchemaOf(Operation(operationId).GetProperty("responses").GetProperty(status.ToString(CultureInfo.InvariantCulture))), body);

    /// <summary>What does not comply in a request body of an operation; empty when it complies.</summary>
    public static IReadOnlyList<string> CheckRequest(string operationId, JsonElement body) =>
        Check(SchemaOf(Operation(operationId).GetProperty("requestBody")), body);

    private static IReadOnlyList<string> Check(string schemaReference, JsonElement body)
    {
        using var strict = JsonDocument.Parse(
            $$"""{ "$ref": "{{DocumentUri}}{{schemaReference}}", "unevaluatedProperties": false }""");
        var schema = JsonSchema.Build(strict.RootElement, Contract.Value.Options);
        var results = schema.Evaluate(body, new EvaluationOptions { OutputFormat = OutputFormat.List });
        return results.IsValid ? [] : [JsonSerializer.Serialize(results)];
    }

    /// <summary>The reference of the JSON body's schema (every one in the document is a reference to a component).</summary>
    private static string SchemaOf(JsonElement responseOrRequest) =>
        responseOrRequest.GetProperty("content").GetProperty("application/json").GetProperty("schema")
            .GetProperty("$ref").GetString()!;

    private static JsonElement Operation(string operationId) =>
        FindOperation(operationId) ?? throw new InvalidOperationException($"The contract has no operation '{operationId}'.");

    private static JsonElement? FindOperation(string operationId) =>
        Contract.Value.Document.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Select(operation => operation.Value)
            .Where(operation => operation.ValueKind == JsonValueKind.Object
                && operation.TryGetProperty("operationId", out var id) && id.GetString() == operationId)
            .Cast<JsonElement?>()
            .FirstOrDefault();

    private static (JsonElement Document, BuildOptions Options) Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "stubs", "resend", "contract", "resend.json");
        var document = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        // The document's schemas are OpenAPI 3.1's dialect of JSON Schema: 2020-12 with its own keywords (`example`, …).
        var options = new BuildOptions { SchemaRegistry = new(), Dialect = Json.Schema.OpenApi.Dialect.OpenApi_31 };
        options.SchemaRegistry.Register(new JsonElementBaseDocument(document, DocumentUri));
        return (document, options);
    }
}
