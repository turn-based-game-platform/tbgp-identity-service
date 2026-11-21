using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The Data Protection key ring lives in the database, each key encrypted under the certificate of the settings
/// (<c>DataProtection</c>): the database holds no key in the open, and a sign-in made on one instance is known to another
/// that reads the ring with the same certificate (no certificate store involved); a certificate or key that is missing or
/// invalid stops the start, naming its key.
/// </summary>
[TestFixture]
public sealed class KeyRingTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task TheKeys_ShouldLieInTheDatabase_EncryptedUnderTheCertificate()
    {
        TestLog.Arrange("a registration page, which protects its anti-forgery token with the ring");
        using var client = CreateClient();
        (await client.GetAsync("/register")).StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Act("read the ring's rows");
        using var scope = Factory.Services.CreateScope();
        var keys = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().DataProtectionKeys
            .Select(k => k.Xml)
            .ToListAsync();

        TestLog.Assert("each key is encrypted to the configured certificate, and no key's secret is in the open");
        using var certificate = X509Certificate2.CreateFromPem(KeyRingCertificate.Certificate);
        var configured = Convert.ToBase64String(certificate.RawData);
        keys.Should().NotBeEmpty();
        foreach (var key in keys.Select(xml => XElement.Parse(xml!)))
        {
            key.Descendants().Should().NotContain(e => e.Name.LocalName == "masterKey");
            key.Descendants().Should().Contain(e => e.Name.LocalName == "encryptedSecret");
            key.Descendants().Where(e => e.Name.LocalName == "X509Certificate").Select(e => e.Value.Trim())
                .Should().ContainSingle().Which.Should().Be(configured);
        }
    }

    [Test]
    public async Task ASignIn_OnOneInstance_ShouldBeKnownToAnother()
    {
        TestLog.Arrange("a confirmed player signs in on the first instance; a second instance starts on the same database and settings");
        var email = UniqueEmail("ring");
        using var first = CreateClient();
        await RegisterAndConfirmAsync(first, email);
        var signIn = await PostLoginAsync(first, email, "Password123");
        signIn.StatusCode.Should().Be(HttpStatusCode.Redirect, await signIn.Content.ReadAsStringAsync());
        var cookie = signIn.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith($".AspNetCore.{IdentityConstants.ApplicationScheme}=", StringComparison.Ordinal))
            .Split(';')[0];
        await using var second = Factory.WithWebHostBuilder(_ => { });
        using var secondClient = second.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

        TestLog.Act("the player app's authorization request goes to the second instance with the sign-in cookie");
        var (path, _) = AuthorizationRequest(BffClient.User);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        var response = await secondClient.SendAsync(request);

        TestLog.Assert("the second instance reads the cookie: it answers the client with a code, not with the sign-in page");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().Should().StartWith(BffClient.User.RedirectUri).And.Contain("code=");
    }

    [TestCase("DataProtection:Certificate", "", "DataProtection:Certificate must be a certificate in PEM")]
    [TestCase("DataProtection:Certificate", "not-a-certificate", "DataProtection:Certificate must be a certificate in PEM")]
    [TestCase("DataProtection:CertificateKey", "", "DataProtection:CertificateKey must be the certificate's RSA private key in PEM")]
    public void ACertificateOrKeyThatIsMissingOrInvalid_ShouldStopTheStart_NamingIt(string key, string value, string named)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }

    [Test]
    public void TheKeyOfAnotherCertificate_ShouldStopTheStart()
    {
        var other = NewCertificate("CN=another certificate");
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("DataProtection:CertificateKey", other.Key));

        var start = () => service.Server;

        start.Should().Throw<Exception>()
            .Where(failure => failure.ToString().Contains("DataProtection:CertificateKey must be the certificate's RSA private key in PEM"));
    }
}
