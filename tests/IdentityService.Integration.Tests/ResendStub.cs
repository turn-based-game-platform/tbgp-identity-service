using WireMock.Logging;
using WireMock.Server;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The email provider's stub in this process: WireMock.Net on the mappings the repository keeps under
/// <c>stubs/resend/mappings</c> — the answers the local stack's stub gives too. A failure is keyed by an agreed value of
/// the request (the constants below).
/// </summary>
public sealed class ResendStub : IDisposable
{
    /// <summary>The key the stub accepts; any other is refused as the provider refuses it.</summary>
    public const string ApiKey = "stub-resend-api-key";

    /// <summary>The recipient the stub refuses (403), as the provider refuses an address the account may not send to.</summary>
    public const string RefusedRecipient = "refused@stub.invalid";

    /// <summary>The template the stub does not know (404).</summary>
    public const string MissingTemplate = "missing-template";

    /// <summary>The template the stub refuses to change or publish (422).</summary>
    public const string RejectedTemplate = "rejected-template";

    /// <summary>The template whose every call fails at the stub (500).</summary>
    public const string FailingTemplate = "provider-failure";

    public static string MappingsFolder { get; } = Path.Combine(AppContext.BaseDirectory, "stubs", "resend", "mappings");

    private readonly WireMockServer _server = WireMockServer.Start();

    public ResendStub() => _server.ReadStaticMappings(MappingsFolder);

    public string Url => _server.Url!;

    /// <summary>The requests the stub received, oldest first.</summary>
    public IReadOnlyList<ILogEntry> Requests => [.. _server.LogEntries];

    /// <summary>What the stub received and answered, a line each — for the message of a failing test.</summary>
    public string Journal => string.Join(Environment.NewLine, _server.LogEntries.Select(entry =>
        $"{entry.RequestMessage.Method} {entry.RequestMessage.Url} → {entry.ResponseMessage.StatusCode} " +
        $"{entry.ResponseMessage.BodyData?.BodyAsString ?? entry.ResponseMessage.BodyData?.BodyAsJson?.ToString()}"));

    public void Dispose() => _server.Dispose();
}
