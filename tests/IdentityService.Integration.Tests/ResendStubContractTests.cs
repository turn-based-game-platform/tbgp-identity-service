using System.Net;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Every answer of the email provider's stub complies with the provider's contract: a success with the response of the
/// operation its title names in the pinned OpenAPI document (no property the contract does not name), an error with the
/// error body the provider documents — its own status, a documented name, a message, nothing else. The tests of the
/// sender and the template routes prove the SDK reads them.
/// </summary>
[TestFixture]
public sealed class ResendStubContractTests
{
    // What a mapping may hold: a request it matches and an answer of its own — a status, headers, a JSON body and how
    // long it waits before it answers. Not a proxy to elsewhere, not a webhook: the stub calls nowhere, wherever it runs.
    private static readonly string[] MappingKeys = ["Title", "Description", "Priority", "Request", "Response"];
    private static readonly string[] ResponseKeys = ["StatusCode", "Headers", "BodyAsJson", "Delay"];

    private static IEnumerable<TestCaseData> Mappings() =>
        Directory.EnumerateFiles(ResendStub.MappingsFolder, "*.json")
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .Select(file => new TestCaseData(file).SetArgDisplayNames(file!));

    [TestCaseSource(nameof(Mappings))]
    public void EachMappingOfTheStub_ShouldAnswerByItself_CallingNowhere(string file)
    {
        using var mapping = JsonDocument.Parse(File.ReadAllText(Path.Combine(ResendStub.MappingsFolder, file)));

        mapping.RootElement.EnumerateObject().Select(property => property.Name).Should().BeSubsetOf(MappingKeys);
        mapping.RootElement.GetProperty("Response").EnumerateObject().Select(property => property.Name)
            .Should().BeSubsetOf(ResponseKeys);
    }

    [TestCaseSource(nameof(Mappings))]
    public void EachAnswerOfTheStub_ShouldComplyWithTheProvidersContract(string file)
    {
        using var mapping = JsonDocument.Parse(File.ReadAllText(Path.Combine(ResendStub.MappingsFolder, file)));
        var title = mapping.RootElement.GetProperty("Title").GetString()!;
        var response = mapping.RootElement.GetProperty("Response");
        var status = response.GetProperty("StatusCode").GetInt32();
        var body = response.GetProperty("BodyAsJson");

        if (status < 400)
        {
            ResendContract.HasOperation(title).Should().BeTrue($"the title names the contract's operation, not '{title}'");
            ResendContract.CheckResponse(title, status, body).ShouldBeNone();
            return;
        }

        title.Should().StartWith("error: ");
        body.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("statusCode", "name", "message");
        body.GetProperty("statusCode").GetInt32().Should().Be(status);
        ResendContract.ErrorNames.Should().Contain(body.GetProperty("name").GetString()!);
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [TestCase(null, "/templates", HttpStatusCode.Unauthorized, "missing_api_key")]
    [TestCase("Bearer", "/templates", HttpStatusCode.Unauthorized, "missing_api_key")]
    [TestCase("Bearer another-key", "/templates", HttpStatusCode.BadRequest, "validation_error")]
    [TestCase("Bearer another-key", "/emails/batch", HttpStatusCode.Unauthorized, "validation_error")]
    [TestCase("Bearer " + ResendStub.ApiKey, "/templates", HttpStatusCode.OK, null)]
    public async Task TheStub_ShouldTakeOnlyItsOwnKey_AsTheProviderTakesOnlyAValidOne(
        string? authorization, string path, HttpStatusCode expected, string? error)
    {
        using var stub = new ResendStub();
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{stub.Url}{path}");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(expected, stub.Journal);
        if (error is not null)
        {
            var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            body.GetProperty("name").GetString().Should().Be(error);
        }
    }
}
