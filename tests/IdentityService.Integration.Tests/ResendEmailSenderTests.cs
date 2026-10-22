using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NUnit.Framework;
using Resend;
using TurnBasedGame.IdentityService.Infrastructure.Services;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Verifies that <see cref="ResendEmailSender"/> builds the correct Resend
/// <see cref="EmailMessage"/> (from/to/template/variables) and delegates to the SDK.
/// The SDK is mocked — no real email is sent, so the test is deterministic.
/// </summary>
[TestFixture]
public sealed class ResendEmailSenderTests
{
    [Test]
    public async Task SendConfirmationAsync_ShouldBuildMessageAndSend()
    {
        // Arrange
        var resend = Substitute.For<IResend>();
        resend.EmailSendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResponse<Guid>(Guid.NewGuid(), null));

        var options = Options.Create(new ResendOptions
        {
            SenderName = "Example Sender",
            SenderEmail = "noreply@example.com",
            ConfirmationTemplateId = "tmpl-123"
        });

        var sender = new ResendEmailSender(resend, options, NullLogger<ResendEmailSender>.Instance);

        // Act
        await sender.SendConfirmationAsync("player@example.com", "http://localhost/confirm?token=abc");

        // Assert
        await resend.Received(1).EmailSendAsync(
            Arg.Is<EmailMessage>(m =>
                m.From!.Email == "noreply@example.com" &&
                m.From.DisplayName == "Example Sender" &&
                m.To.Count == 1 &&
                m.To[0].Email == "player@example.com" &&
                m.Template!.TemplateId == "tmpl-123" &&
                m.Template.Variables!["confirmationUrl"].ToString() == "http://localhost/confirm?token=abc"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SendConfirmationAsync_WhenSdkFails_ShouldThrow()
    {
        // Arrange
        var resend = Substitute.For<IResend>();
        resend.EmailSendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResponse<Guid>(
                new ResendException(System.Net.HttpStatusCode.BadRequest, ErrorType.InvalidFromAddress, "bad from"),
                null));

        var options = Options.Create(new ResendOptions
        {
            SenderEmail = "noreply@example.com",
            ConfirmationTemplateId = "tmpl-123"
        });

        var sender = new ResendEmailSender(resend, options, NullLogger<ResendEmailSender>.Instance);

        // Act
        var act = () => sender.SendConfirmationAsync("player@example.com", "http://localhost/confirm");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
