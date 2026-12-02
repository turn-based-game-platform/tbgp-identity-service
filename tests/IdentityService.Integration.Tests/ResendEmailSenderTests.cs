using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The confirmation email goes through the Resend SDK to the API address of the settings — here the provider's stub,
/// over HTTP: the request carries the key, the sender, the recipient and the template with the link, as the provider's
/// contract says; an email or a key the provider refuses fails the send (the consumer then retries it); the provider's
/// settings are checked at start.
/// </summary>
[TestFixture]
public sealed class ResendEmailSenderTests : IdentityIntegrationTestBase
{
    private const string Link = "http://localhost/confirm-email?userId=1&token=abc";

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddLogging(logging => logging.AddFakeLogging().AddFilter<FakeLoggerProvider>(null, LogLevel.Information));

    [Test]
    public async Task TheConfirmationEmail_ShouldReachTheProvider_AsItsContractSays()
    {
        TestLog.Arrange("a player's address");
        var email = UniqueEmail("sent");

        TestLog.Act("the service sends the confirmation email");
        await SendAsync(Factory, email);

        TestLog.Assert("the provider got one email: the key, the sender, the recipient and the template with the link");
        var request = EmailProvider.Requests.Select(exchange => exchange.Request)
            .Single(message => message.Path == "/emails" && message.Body?.Contains(email) == true);
        request.Headers.Should().ContainKey("Authorization").WhoseValue.Should().Equal($"Bearer {ResendStub.ApiKey}");
        var body = JsonNode.Parse(request.Body!)!.AsObject();
        body["from"]!.GetValue<string>().Should().Be("Platform <noreply@stub.invalid>");
        body["to"]!.AsArray().Select(to => to!.GetValue<string>()).Should().Equal(email);
        body["template"]!["id"]!.GetValue<string>().Should().Be("email-confirmation");
        body["template"]!["variables"]!["confirmationUrl"]!.GetValue<string>().Should().Be(Link);

        TestLog.Assert("the request complies with the provider's contract, the subject left to the template");
        // The contract marks the subject required, but the provider's sending documentation lets a template's own
        // subject stand in for it; the subject is the template's, so an admin changes it with the template.
        body.ContainsKey("subject").Should().BeFalse();
        body["subject"] = "the template's subject";
        ResendContract.CheckRequest("emails/send", JsonSerializer.SerializeToElement(body)).ShouldBeNone();
    }

    [TestCase("password-reset", "resetUrl")]
    [TestCase("password-reset-notice", "forgotPasswordUrl")]
    [TestCase("email-change-confirmation", "confirmationUrl")]
    [TestCase("passkey-addition", "confirmationUrl")]
    [TestCase("passkey-removal", "confirmationUrl")]
    public async Task AnAccountsEmail_ShouldReachTheProvider_ByItsTemplate_AsItsContractSays(string template, string variable)
    {
        TestLog.Arrange("a player's address");
        var email = UniqueEmail(template);

        TestLog.Act($"the service sends the email of the template {template}");
        using (var scope = Factory.Services.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            await (template switch
            {
                "password-reset" => sender.SendPasswordResetAsync(email, Link),
                "password-reset-notice" => sender.SendPasswordResetNoticeAsync(email, Link),
                "email-change-confirmation" => sender.SendEmailChangeAsync(email, Link),
                "passkey-addition" => sender.SendPasskeyAdditionAsync(email, Link),
                _ => sender.SendPasskeyRemovalAsync(email, Link)
            });
        }

        TestLog.Assert("the provider got one email by that template, its link in its one variable, as the contract says");
        var request = EmailProvider.Requests.Select(exchange => exchange.Request)
            .Single(message => message.Path == "/emails" && message.Body?.Contains(email) == true);
        var body = JsonNode.Parse(request.Body!)!.AsObject();
        body["template"]!["id"]!.GetValue<string>().Should().Be(template);
        body["template"]!["variables"]!.AsObject().Select(pair => pair.Key).Should().Equal(variable);
        body["template"]!["variables"]![variable]!.GetValue<string>().Should().Be(Link);
        body["subject"] = "the template's subject";
        ResendContract.CheckRequest("emails/send", JsonSerializer.SerializeToElement(body)).ShouldBeNone();
    }

    [Test]
    public async Task TheEmailChangeNotice_ShouldReachTheProvider_NamingTheNewAddress_AndTheLinkGivingTheOldOneBack()
    {
        var email = UniqueEmail("email-change-notice");

        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendEmailChangeNoticeAsync(email, "n•••@example.com", Link);
        }

        var request = EmailProvider.Requests.Select(exchange => exchange.Request)
            .Single(message => message.Path == "/emails" && message.Body?.Contains(email) == true);
        var body = JsonNode.Parse(request.Body!)!.AsObject();
        body["template"]!["id"]!.GetValue<string>().Should().Be("email-change-notice");
        body["template"]!["variables"]!.AsObject().Select(pair => pair.Key).Should().Equal("newEmail", "revertUrl");
        body["template"]!["variables"]!["revertUrl"]!.GetValue<string>().Should().Be(Link);
        body["subject"] = "the template's subject";
        ResendContract.CheckRequest("emails/send", JsonSerializer.SerializeToElement(body)).ShouldBeNone();
    }

    [TestCase(AddressAttempt.Registration, "register a new account with this address")]
    [TestCase(AddressAttempt.EmailChange, "change another account's email to this address")]
    public async Task TheAddressAttemptNotice_ShouldReachTheProvider_NamingWhatWasTried_AsItsContractSays(AddressAttempt attempt, string tried)
    {
        TestLog.Arrange("an account's address");
        var email = UniqueEmail("address-attempt");

        TestLog.Act($"the service tells the address someone tried it: {attempt}");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAddressAttemptNoticeAsync(email, attempt, Link);
        }

        TestLog.Assert("the provider got one email by its template: what was tried, as the template's sentence takes it, and the reset page");
        var request = EmailProvider.Requests.Select(exchange => exchange.Request)
            .Single(message => message.Path == "/emails" && message.Body?.Contains(email) == true);
        var body = JsonNode.Parse(request.Body!)!.AsObject();
        body["template"]!["id"]!.GetValue<string>().Should().Be("address-attempt-notice");
        body["template"]!["variables"]!.AsObject().Select(pair => pair.Key).Should().Equal("attempt", "forgotPasswordUrl");
        body["template"]!["variables"]!["attempt"]!.GetValue<string>().Should().Be(tried);
        body["template"]!["variables"]!["forgotPasswordUrl"]!.GetValue<string>().Should().Be(Link);
        body["subject"] = "the template's subject";
        ResendContract.CheckRequest("emails/send", JsonSerializer.SerializeToElement(body)).ShouldBeNone();
    }

    [Test]
    public async Task AnEmailTheProviderRefuses_ShouldFailTheSend_ItsLineAWarning()
    {
        var send = () => SendAsync(Factory, ResendStub.RefusedRecipient);

        await send.Should().ThrowAsync<InvalidOperationException>();
        AnswerTo(ResendStub.RefusedRecipient).Should().Be((HttpStatusCode.Forbidden, "validation_error"), EmailProvider.Journal);
        ProviderLines(Factory).Last().Should().Be("ProviderRefused", "the provider answered, and refused");
        Factory.Services.GetFakeLogCollector().GetSnapshot().Last(record => record.Id.Name == "ProviderRefused").Level
            .Should().Be(LogLevel.Warning, "the consumer retries the send, and the bus writes its failure once, as an Error");
    }

    [Test]
    public async Task AnEmailTheProviderAccepts_ShouldWriteNoLineOfTheSendersAtInformation()
    {
        await SendAsync(Factory, UniqueEmail("accepted"));

        Factory.Services.GetFakeLogCollector().GetSnapshot().Should().NotContain(
            record => record.Id.Name == "ProviderAccepted",
            "the consumer's line names the account the email went to; the provider's id of it is a detail, at Debug");
    }

    [Test]
    public async Task AKeyTheProviderRefuses_ShouldFailTheSend()
    {
        TestLog.Arrange("the service with a key the provider does not know");
        await using var wrongKey = Factory.WithWebHostBuilder(builder => builder.UseSetting("Resend:ApiKey", "a-wrong-key"));
        var email = UniqueEmail("wrong-key");

        TestLog.Act("it sends the confirmation email");
        var send = () => SendAsync(wrongKey, email);

        TestLog.Assert("the send fails: the provider refused the key");
        await send.Should().ThrowAsync<InvalidOperationException>();
        AnswerTo(email).Should().Be((HttpStatusCode.Unauthorized, "validation_error"), EmailProvider.Journal);
    }

    [Test]
    public async Task AProviderThatDoesNotAnswerInTime_ShouldFailTheSend_AtItsTimeout()
    {
        TestLog.Arrange("the service waiting a second for the provider, which answers the slow recipient after five");
        await using var impatient = Factory.WithWebHostBuilder(builder => builder.UseSetting("Resend:Timeout", "00:00:01"));
        _ = impatient.Server; // started before the clock: only the send is timed
        var clock = Stopwatch.StartNew();

        TestLog.Act("it sends the confirmation email");
        var send = () => SendAsync(impatient, ResendStub.SlowRecipient);

        TestLog.Assert("the send fails at the timeout, long before the late answer — the consumer then retries it");
        await send.Should().ThrowAsync<TimeoutException>();
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        ProviderLines(impatient).Should().Equal(["ProviderUnavailable"], "the provider did not answer — it refused nothing");
    }

    [Test]
    public async Task AProviderThatCannotBeReached_ShouldFailTheSend_LoggedAsNotAnswering()
    {
        TestLog.Arrange("the service pointed at a local address where nothing listens");
        await using var unreachable = Factory.WithWebHostBuilder(builder => builder.UseSetting("Resend:ApiUrl", "http://localhost:9/"));

        TestLog.Act("it sends the confirmation email");
        var send = () => SendAsync(unreachable, UniqueEmail("unreachable"));

        TestLog.Assert("the send fails — the consumer then retries it — and the log says the provider did not answer");
        await send.Should().ThrowAsync<InvalidOperationException>();
        ProviderLines(unreachable).Should().Equal(["ProviderUnavailable"], "no answer came — nothing was refused");
    }

    [TestCase("Resend:Timeout", "00:00:00", "Resend:Timeout must be positive")]
    [TestCase("Resend:ApiUrl", "", "Resend:ApiUrl must be an https address")]
    [TestCase("Resend:ApiUrl", "http://email.example", "Resend:ApiUrl must be an https address")]
    [TestCase("Resend:ApiKey", "", "Resend:ApiKey is required")]
    [TestCase("Resend:SenderEmail", "not-an-address", "Resend:SenderEmail must be an email address")]
    [TestCase("Resend:Templates:Confirmation", "", "Resend:Templates:Confirmation is required")]
    [TestCase("Resend:Templates:PasswordReset", "", "Resend:Templates:PasswordReset is required")]
    [TestCase("Resend:Templates:PasswordResetNotice", "", "Resend:Templates:PasswordResetNotice is required")]
    [TestCase("Resend:Templates:EmailChange", "", "Resend:Templates:EmailChange is required")]
    [TestCase("Resend:Templates:EmailChangeNotice", "", "Resend:Templates:EmailChangeNotice is required")]
    [TestCase("Resend:Templates:PasskeyAddition", "", "Resend:Templates:PasskeyAddition is required")]
    [TestCase("Resend:Templates:PasskeyRemoval", "", "Resend:Templates:PasskeyRemoval is required")]
    [TestCase("Resend:Templates:AddressAttemptNotice", "", "Resend:Templates:AddressAttemptNotice is required")]
    public void AnInvalidProviderSetting_ShouldStopTheStart_NamingItsKey(string key, string value, string named)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }

    /// <summary>The lines a service wrote about the provider's failures, in order.</summary>
    private static List<string> ProviderLines(WebApplicationFactory<Program> service) =>
        service.Services.GetFakeLogCollector().GetSnapshot()
            .Select(record => record.Id.Name)
            .OfType<string>()
            .Where(name => name is "ProviderUnavailable" or "ProviderRefused")
            .ToList();

    /// <summary>The status and the error name the stub answered the last email to the address with.</summary>
    private (HttpStatusCode Status, string? Error) AnswerTo(string email)
    {
        var answer = EmailProvider.Requests.Last(exchange => exchange.Request.Body?.Contains(email) == true).Response;
        var body = JsonDocument.Parse(answer.BodyData?.BodyAsString ?? answer.BodyData!.BodyAsJson!.ToString()!).RootElement;
        return ((HttpStatusCode)Convert.ToInt32(answer.StatusCode, System.Globalization.CultureInfo.InvariantCulture),
            body.TryGetProperty("name", out var name) ? name.GetString() : null);
    }

    private static async Task SendAsync(WebApplicationFactory<Program> service, string email)
    {
        using var scope = service.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendConfirmationAsync(email, Link);
    }
}
