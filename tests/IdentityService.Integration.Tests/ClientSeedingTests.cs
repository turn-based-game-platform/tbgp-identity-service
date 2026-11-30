using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The BFFs' clients come from the settings (<c>Clients</c>), and a start brings a client already in the database up to
/// them: changing a BFF's address or secret is a change of the environment file and a restart, never a hand edit of the
/// database. A fixture of its own: it changes a client of its database.
/// </summary>
[TestFixture]
public sealed class ClientSeedingTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task AClientAlreadyInTheDatabase_ShouldBeBroughtUpToItsSettings_AtTheNextStart()
    {
        TestLog.Arrange("the player app's client, seeded with the first settings; then new addresses and secret in the settings");
        const string newRedirect = "https://play.example/signin-oidc";
        const string newPostLogoutRedirect = "https://play.example/signout-callback-oidc";
        const string newSecret = "a-new-secret";
        using var restarted = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Clients:UserBff:RedirectUri", newRedirect);
            builder.UseSetting("Clients:UserBff:PostLogoutRedirectUri", newPostLogoutRedirect);
            builder.UseSetting("Clients:UserBff:ClientSecret", newSecret);
        });

        TestLog.Act("the service starts again");
        _ = restarted.Server;

        TestLog.Assert("the client in the database has the new addresses and the new secret, the old ones no longer");
        using var scope = restarted.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var client = await manager.FindByClientIdAsync(OpenIddictClientSeeder.UserBffClientId);
        (await manager.GetRedirectUrisAsync(client!)).Should().Equal(newRedirect);
        (await manager.GetPostLogoutRedirectUrisAsync(client!)).Should().Equal(newPostLogoutRedirect);
        (await manager.ValidateClientSecretAsync(client!, newSecret)).Should().BeTrue();
        (await manager.ValidateClientSecretAsync(client!, "dev-secret-change-me")).Should().BeFalse();
    }

    [TestCase(OpenIddictClientSeeder.UserBffClientId)]
    [TestCase(OpenIddictClientSeeder.AdminBffClientId)]
    public async Task AClient_ShouldBeThePlatformsOwnApp_WhoseConsentIsImplied(string clientId)
    {
        // No page asks a player to consent to the platform's own apps, and the client says so: an explicit consent type
        // would promise a consent step the authorization endpoint never takes.
        using var scope = Factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        var client = await manager.FindByClientIdAsync(clientId);

        (await manager.GetConsentTypeAsync(client!)).Should().Be(OpenIddictConstants.ConsentTypes.Implicit);
    }

    [TestCase("Clients:UserBff:RedirectUri", "http://play.example/signin-oidc", "Clients:UserBff:RedirectUri must be an https address")]
    [TestCase("Clients:AdminBff:RedirectUri", "", "Clients:AdminBff:RedirectUri must be an https address")]
    [TestCase("Clients:UserBff:PostLogoutRedirectUri", "http://play.example/signout-callback-oidc", "Clients:UserBff:PostLogoutRedirectUri must be an https address")]
    [TestCase("Clients:AdminBff:PostLogoutRedirectUri", "", "Clients:AdminBff:PostLogoutRedirectUri must be an https address")]
    [TestCase("Clients:UserBff:ClientSecret", "", "Clients:UserBff:ClientSecret is required")]
    [TestCase("Clients:AdminBff:ClientSecret", "", "Clients:AdminBff:ClientSecret is required")]
    public void AnInvalidClientSetting_ShouldStopTheStart_NamingItsKey(string key, string value, string named)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }
}
