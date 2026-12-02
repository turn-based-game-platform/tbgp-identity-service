using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The committed settings hold only the service's behaviour: the database, Redis, the broker, the object storage, the
/// public addresses, the keys and the key ring's certificate, the BFFs' clients, the email provider (but its timeout and
/// the templates the emails are made of), the owner and Seq are the deployment's environment, which comes from its
/// environment file.
/// </summary>
[TestFixture]
public sealed class SettingsTests
{
    [Test]
    public void TheCommittedSettings_ShouldHoldOnlyTheServicesBehaviour()
    {
        var settings = Path.Combine(TestContext.CurrentContext.TestDirectory, "appsettings.json");

        SettingsChecks.EnvironmentKeysIn(
                settings,
                "Logging",
                "AllowedHosts",
                "Messaging",
                "Scheduler",
                "Auth:ConfirmationEmailCooldown",
                "Auth:EmailConfirmationTokenLifetime",
                "Auth:AccessTokenLifetime",
                "Auth:SignInLifetime",
                "Auth:UnconfirmedAccountLifetime",
                "Auth:PasswordResetEmailCooldown",
                "Auth:PasswordResetTokenLifetime",
                "Auth:EmailChangeEmailCooldown",
                "Auth:PasskeyChangeEmailCooldown",
                "Auth:AddressAttemptEmailCooldown",
                "Auth:EmailRevertLifetime",
                "Auth:Lockout",
                "Auth:SignInLimit",
                "Auth:RegistrationLimit",
                "Resend:Timeout",
                "Resend:Templates",
                "Serilog:WriteTo:Console")
            .ShouldBeNone();
    }

    [Test]
    public void OpenIddictsLines_ShouldStartAtWarning()
    {
        // OpenIddict writes a line at Information for every request it handles — the endpoint it matched, the request it
        // read; the service's own lines tell a sign-in, so OpenIddict's categories start at Warning.
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(TestContext.CurrentContext.TestDirectory, "appsettings.json")).Build();
        using var logging = LoggerFactory.Create(builder => builder.AddConfiguration(settings.GetSection("Logging")).AddFakeLogging());

        logging.CreateLogger("OpenIddict.Server.OpenIddictServerDispatcher").IsEnabled(LogLevel.Information).Should().BeFalse();
    }
}
