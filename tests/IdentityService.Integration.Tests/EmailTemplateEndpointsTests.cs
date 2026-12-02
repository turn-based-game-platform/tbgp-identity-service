using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The email-template routes are the owner's, and pass through to the provider — here its stub, over HTTP through the
/// real SDK: an admin is refused, a call the provider accepts answers as the route promises, the template the routes send
/// complies with the provider's contract, and a failed call becomes the platform problem for what went wrong: an unknown
/// template → 404, a template the provider rejects → 422 carrying the provider's reason (it is about the owner's own
/// input), any other failure → 502 naming only the dependency.
/// </summary>
[TestFixture]
public sealed class EmailTemplateEndpointsTests : IdentityIntegrationTestBase
{
    protected override void ConfigureSettings(IWebHostBuilder builder) => ConfigureTheRunsOwner(builder);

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
    [TestCase("PATCH", "/admin/email-templates/" + Template, true, HttpStatusCode.NoContent)]
    [TestCase("DELETE", "/admin/email-templates/" + Template, false, HttpStatusCode.NoContent)]
    [TestCase("POST", "/admin/email-templates/" + Template + "/publish", false, HttpStatusCode.NoContent)]
    public async Task ACallTheProviderAccepts_ShouldAnswerAsTheRoutePromises(string method, string path, bool withTemplate, HttpStatusCode expected)
    {
        var (client, token) = await OwnerAsync();

        var response = await client.SendAsync(Bearer(new HttpMethod(method), path, token, withTemplate ? TemplateBody : null));

        response.StatusCode.Should().Be(expected, $"{await response.Content.ReadAsStringAsync()}{Environment.NewLine}{EmailProvider.Journal}");
    }

    [Test]
    public async Task TheTemplates_ShouldBeTheOwners_NotAnAdmins()
    {
        // A template is what the platform sends in its own name — the confirmation email among them: an admin who could
        // change one could stop the registrations or send any text from the platform's address.
        TestLog.Arrange("an admin, and the owner");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("template-admin"), admin: true);
        var (owner, ownerToken) = await OwnerAsync();
        var sentBefore = EmailProvider.Requests.Count;

        TestLog.Act("each lists the templates");
        var byAdmin = await admin.SendAsync(Bearer(HttpMethod.Get, "/admin/email-templates", adminToken));
        var sentForTheAdmin = EmailProvider.Requests.Count - sentBefore;
        var byOwner = await owner.SendAsync(Bearer(HttpMethod.Get, "/admin/email-templates", ownerToken));

        TestLog.Assert("the admin is refused before the provider is asked; the owner gets the list");
        await byAdmin.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
        sentForTheAdmin.Should().Be(0);
        byOwner.StatusCode.Should().Be(HttpStatusCode.OK, await byOwner.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task TheTemplateTheRoutesSend_ShouldComplyWithTheProvidersContract()
    {
        TestLog.Arrange("the owner");
        var (client, token) = await OwnerAsync();

        TestLog.Act("the owner creates a template and changes one");
        (await client.SendAsync(Bearer(HttpMethod.Post, "/admin/email-templates", token, TemplateBody)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.SendAsync(Bearer(HttpMethod.Patch, $"/admin/email-templates/{Template}", token, TemplateBody)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        TestLog.Assert("both requests the provider got comply with its contract");
        var created = EmailProvider.Requests.Last(exchange => exchange.Request is { Method: "POST", Path: "/templates" });
        var changed = EmailProvider.Requests.Last(exchange => exchange.Request is { Method: "PATCH", Path: $"/templates/{Template}" });
        ResendContract.CheckRequest("templates/create", JsonDocument.Parse(created.Request.Body!).RootElement).Should().BeEmpty();
        ResendContract.CheckRequest("templates/update", JsonDocument.Parse(changed.Request.Body!).RootElement).Should().BeEmpty();
    }

    [TestCase("POST", "/admin/email-templates")]
    [TestCase("PATCH", "/admin/email-templates/" + Template)]
    public async Task ATemplateWithoutItsVariables_ShouldBe400_AndNotReachTheProvider(string method, string path)
    {
        TestLog.Arrange("the owner, and a template without its variables (the SDK would send a null the provider takes not)");
        var (client, token) = await OwnerAsync();
        var sentBefore = EmailProvider.Requests.Count;

        TestLog.Act("the owner sends it");
        var response = await client.SendAsync(Bearer(new HttpMethod(method), path, token, TemplateBodyWithoutVariables));

        TestLog.Assert("400 under variables, and the provider got nothing");
        var error = (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation"))
            .GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("variables");
        error.GetProperty("code").GetString().Should().Be("Validation.NotNull");
        EmailProvider.Requests.Count.Should().Be(sentBefore);
    }

    [Test]
    public async Task UnknownTemplate_ShouldBe404()
    {
        var (client, token) = await OwnerAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/admin/email-templates/{ResendStub.MissingTemplate}", token));

        var body = await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "EmailTemplate.NotFound");
        body.GetProperty("params").GetProperty("templateId").GetString().Should().Be(ResendStub.MissingTemplate);
    }

    [Test]
    public async Task RejectedTemplate_ShouldBe422_WithTheProvidersReason()
    {
        var (client, token) = await OwnerAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/email-templates/{ResendStub.RejectedTemplate}/publish", token));

        var body = await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, "EmailTemplate.Rejected");
        body.GetProperty("params").GetProperty("reason").GetString().Should().Be("The `confirmationUrl` variable is used but not declared.");
    }

    [Test]
    public async Task ProviderFailure_ShouldBe502_WithoutTheProvidersMessage()
    {
        var (client, token) = await OwnerAsync();

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/email-templates/{ResendStub.FailingTemplate}/publish", token));

        var body = await response.ShouldBeProblemAsync(HttpStatusCode.BadGateway, "General.UpstreamFailure");
        body.GetRawText().Should().NotContain("An unexpected error occurred", "the provider's own message stays in the log");
        body.GetProperty("params").GetProperty("dependency").GetString().Should().Be("email-provider");
    }

    private async Task<(HttpClient Client, string Token)> OwnerAsync() => (CreateClient(), await OwnerTokenAsync());
}
