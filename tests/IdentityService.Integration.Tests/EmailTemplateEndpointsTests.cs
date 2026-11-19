using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The email-template routes pass through to the provider — here its stub, over HTTP through the real SDK: a call the
/// provider accepts answers as the route promises, the template the routes send complies with the provider's contract,
/// and a failed call becomes the platform problem for what went wrong: an unknown template → 404, a template the provider
/// rejects → 422 carrying the provider's reason (it is about the admin's own input), any other failure → 502 naming only
/// the dependency.
/// </summary>
[TestFixture]
public sealed class EmailTemplateEndpointsTests : IdentityIntegrationTestBase
{
    private const string Template = "email-confirmation";

    private static readonly object TemplateBody = new
    {
        name = "Email confirmation",
        from = "Platform <noreply@stub.invalid>",
        subject = "Confirm your email",
        html = "<p><a href=\"{{{confirmationUrl}}}\">Confirm your email</a></p>",
        variables = new[] { new { key = "confirmationUrl", type = "string" } },
    };

    private static readonly object TemplateBodyWithoutVariables = new
    {
        name = "Email confirmation",
        subject = "Confirm your email",
        html = "<p>Welcome</p>",
    };

    [TestCase("GET", "/admin/email-templates", false, HttpStatusCode.OK)]
    [TestCase("GET", "/admin/email-templates/" + Template, false, HttpStatusCode.OK)]
    [TestCase("POST", "/admin/email-templates", true, HttpStatusCode.Created)]
    [TestCase("PATCH", "/admin/email-templates/" + Template, true, HttpStatusCode.OK)]
    [TestCase("DELETE", "/admin/email-templates/" + Template, false, HttpStatusCode.NoContent)]
    [TestCase("POST", "/admin/email-templates/" + Template + "/publish", false, HttpStatusCode.OK)]
    public async Task ACallTheProviderAccepts_ShouldAnswerAsTheRoutePromises(string method, string path, bool withTemplate, HttpStatusCode expected)
    {
        var (client, token) = await AdminAsync();

        var response = await client.SendAsync(Bearer(new HttpMethod(method), path, token, withTemplate ? TemplateBody : null));

        response.StatusCode.Should().Be(expected, $"{await response.Content.ReadAsStringAsync()}{Environment.NewLine}{EmailProvider.Journal}");
    }

    [Test]
    public async Task TheTemplateTheRoutesSend_ShouldComplyWithTheProvidersContract()
    {
        TestLog.Arrange("an admin");
        var (client, token) = await AdminAsync();

        TestLog.Act("the admin creates a template and changes one");
        (await client.SendAsync(Bearer(HttpMethod.Post, "/admin/email-templates", token, TemplateBody)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.SendAsync(Bearer(HttpMethod.Patch, $"/admin/email-templates/{Template}", token, TemplateBody)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Assert("both requests the provider got comply with its contract");
        var created = EmailProvider.Requests.Last(entry => entry.RequestMessage is { Method: "POST", Path: "/templates" });
        var changed = EmailProvider.Requests.Last(entry => entry.RequestMessage is { Method: "PATCH", Path: $"/templates/{Template}" });
        ResendContract.CheckRequest("templates/create", JsonDocument.Parse(created.RequestMessage.Body!).RootElement).Should().BeEmpty();
        ResendContract.CheckRequest("templates/update", JsonDocument.Parse(changed.RequestMessage.Body!).RootElement).Should().BeEmpty();
    }

    [TestCase("POST", "/admin/email-templates")]
    [TestCase("PATCH", "/admin/email-templates/" + Template)]
    public async Task ATemplateWithoutItsVariables_ShouldBe400_AndNotReachTheProvider(string method, string path)
    {
        TestLog.Arrange("an admin, and a template without its variables (the SDK would send a null the provider takes not)");
        var (client, token) = await AdminAsync();
        var sentBefore = EmailProvider.Requests.Count;

        TestLog.Act("the admin sends it");
        var response = await client.SendAsync(Bearer(new HttpMethod(method), path, token, TemplateBodyWithoutVariables));

        TestLog.Assert("400 under variables, and the provider got nothing");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("variables");
        error.GetProperty("code").GetString().Should().Be("Validation.NotNull");
        EmailProvider.Requests.Count.Should().Be(sentBefore);
    }

    [Test]
    public async Task UnknownTemplate_ShouldBe404()
    {
        var (client, token) = await AdminAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/admin/email-templates/{ResendStub.MissingTemplate}", token));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("EmailTemplate.NotFound");
        body.GetProperty("params").GetProperty("templateId").GetString().Should().Be(ResendStub.MissingTemplate);
    }

    [Test]
    public async Task RejectedTemplate_ShouldBe422_WithTheProvidersReason()
    {
        var (client, token) = await AdminAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/email-templates/{ResendStub.RejectedTemplate}/publish", token));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("EmailTemplate.Rejected");
        body.GetProperty("params").GetProperty("reason").GetString().Should().Be("The `confirmationUrl` variable is used but not declared.");
    }

    [Test]
    public async Task ProviderFailure_ShouldBe502_WithoutTheProvidersMessage()
    {
        var (client, token) = await AdminAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/email-templates/{ResendStub.FailingTemplate}/publish", token));

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        var raw = await response.Content.ReadAsStringAsync();
        raw.Should().NotContain("An unexpected error occurred", "the provider's own message stays in the log");
        var body = JsonDocument.Parse(raw).RootElement;
        body.GetProperty("errorCode").GetString().Should().Be("General.UpstreamFailure");
        body.GetProperty("params").GetProperty("dependency").GetString().Should().Be("email-provider");
    }

    private async Task<(HttpClient Client, string Token)> AdminAsync()
    {
        var client = CreateClient();
        return (client, await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("template-admin"), admin: true));
    }
}
