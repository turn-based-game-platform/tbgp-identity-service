using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The keys of the tokens come from the settings (<c>Auth:Keys</c>): the key set publishes the configured signing key under
/// its thumbprint, the same in every instance and after every restart; a key that is missing or no private key stops the
/// start, naming its key.
/// </summary>
[TestFixture]
public sealed class TokenKeysTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task TheKeySet_ShouldPublishTheConfiguredSigningKey()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/.well-known/jwks");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var published = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("keys")
            .EnumerateArray().Select(key => (Kid: key.GetProperty("kid").GetString(), N: key.GetProperty("n").GetString()))
            .ToList();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(SigningKey);
        var expected = new RsaSecurityKey(rsa);
        published.Should().ContainSingle().Which.Should().Be((
            Base64UrlEncoder.Encode(expected.ComputeJwkThumbprint()),
            Base64UrlEncoder.Encode(rsa.ExportParameters(includePrivateParameters: false).Modulus)));
    }

    [TestCase("Auth:Keys:Signing", "")]
    [TestCase("Auth:Keys:Signing", "not-a-key")]
    [TestCase("Auth:Keys:Encryption", "")]
    public void AKeyThatIsMissingOrNotAKey_ShouldStopTheStart_NamingIt(string key, string value)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains($"{key} must be an RSA private key in PEM"));
    }

    [Test]
    public void APublicKeyOnly_ShouldStopTheStart()
    {
        using var rsa = RSA.Create(2048);
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:Keys:Signing", rsa.ExportRSAPublicKeyPem()));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:Keys:Signing must be an RSA private key in PEM"));
    }
}
