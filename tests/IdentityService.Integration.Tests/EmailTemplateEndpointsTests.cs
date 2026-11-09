using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NUnit.Framework;
using Platform.Shared.Testing;
using Resend;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A failed email-provider call becomes the platform problem for what went wrong, with the provider
/// replaced by a substitute: an unknown template → 404, a template the provider rejects → 422 carrying the
/// provider's reason (it is about the admin's own input), any other failure → 502 naming only the dependency.
/// </summary>
[TestFixture]
public sealed class EmailTemplateEndpointsTests : IdentityIntegrationTestBase
{
    private readonly IResend _resend = Substitute.For<IResend>();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton(_resend);

    [Test]
    public async Task UnknownTemplate_ShouldBe404()
    {
        TestLog.Arrange("the provider knows no template 'missing'");
        _resend.TemplateRetrieveAsync("missing", Arg.Any<CancellationToken>())
            .Returns(new ResendResponse<Template>(ProviderError(HttpStatusCode.NotFound, "Template not found"), null));
        var (client, token) = await AdminAsync();

        TestLog.Act("an admin reads it");
        var response = await client.SendAsync(Bearer(HttpMethod.Get, "/admin/email-templates/missing", token));

        TestLog.Assert("404 EmailTemplate.NotFound naming the template");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("EmailTemplate.NotFound");
        body.GetProperty("params").GetProperty("templateId").GetString().Should().Be("missing");
    }

    [Test]
    public async Task RejectedTemplate_ShouldBe422_WithTheProvidersReason()
    {
        TestLog.Arrange("the provider rejects publishing template 'broken'");
        _resend.TemplatePublishAsync("broken", Arg.Any<CancellationToken>())
            .Returns(new ResendResponse(ProviderError(HttpStatusCode.UnprocessableEntity, "Variable confirmationUrl is not defined"), null));
        var (client, token) = await AdminAsync();

        TestLog.Act("an admin publishes it");
        var response = await client.SendAsync(Bearer(HttpMethod.Post, "/admin/email-templates/broken/publish", token));

        TestLog.Assert("422 EmailTemplate.Rejected with the provider's reason");
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("EmailTemplate.Rejected");
        body.GetProperty("params").GetProperty("reason").GetString().Should().Be("Variable confirmationUrl is not defined");
    }

    [Test]
    public async Task ProviderFailure_ShouldBe502_WithoutTheProvidersMessage()
    {
        TestLog.Arrange("the provider refuses the API key");
        _resend.TemplatePublishAsync("any", Arg.Any<CancellationToken>())
            .Returns(new ResendResponse(ProviderError(HttpStatusCode.Unauthorized, "API key re_live_secret is invalid"), null));
        var (client, token) = await AdminAsync();

        TestLog.Act("an admin publishes a template");
        var response = await client.SendAsync(Bearer(HttpMethod.Post, "/admin/email-templates/any/publish", token));

        TestLog.Assert("502 General.UpstreamFailure naming only the dependency");
        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        var raw = await response.Content.ReadAsStringAsync();
        raw.Should().NotContain("re_live_secret", "the provider's own message stays in the log");
        var body = JsonDocument.Parse(raw).RootElement;
        body.GetProperty("errorCode").GetString().Should().Be("General.UpstreamFailure");
        body.GetProperty("params").GetProperty("dependency").GetString().Should().Be("email-provider");
    }

    // The endpoints map a failure by its HTTP status only, so the provider's own error type does not matter.
    private static ResendException ProviderError(HttpStatusCode status, string message) => new(status, default, message);

    private async Task<(HttpClient Client, string Token)> AdminAsync()
    {
        var client = CreateClient();
        return (client, await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("template-admin"), admin: true));
    }
}
