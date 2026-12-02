using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// How and when the account signed in here, named in the identity token, where OpenID Connect defines them: <c>amr</c> — the
/// password (<c>pwd</c>) or a passkey (<c>pop</c>), an array — and <c>auth_time</c>. It is the sign-in's own record: each use
/// of the sign-in checks the security stamp and issues the cookie anew, a change of password renews it, a refresh restores
/// the tokens' principal — and none of them changes how or when the person signed in.
/// </summary>
[TestFixture]
public sealed class SignInMethodTests : IdentityIntegrationTestBase
{
    /// <summary>The service's clock: a test moves it instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [Test]
    public async Task APasswordSignIn_ShouldBeNamedInTheIdentityToken_WithItsTime()
    {
        TestLog.Arrange("a player signs in here with the password");
        var client = CreateClient();
        var email = UniqueEmail("password-sign-in");
        await RegisterAndConfirmAsync(client, email);
        var signedInAt = _clock.GetUtcNow();
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("an app gets its tokens");
        var tokens = await TokensOfSignInAsync(client);

        TestLog.Assert("the identity token names the password and the sign-in's time");
        MethodsOf(tokens.id_token!).Should().Equal(SignInClaims.Password);
        AuthTimeOf(tokens.id_token!).Should().Be(signedInAt.ToUnixTimeSeconds());
    }

    [Test]
    public async Task APasskeySignIn_ShouldBeNamedInTheIdentityToken_WithItsTime()
    {
        TestLog.Arrange("a player with a key signs in with it");
        var (browser, signedInAt) = await SignedInWithAKeyAsync("passkey-sign-in");

        TestLog.Act("an app gets its tokens");
        var tokens = await TokensOfSignInAsync(browser);

        TestLog.Assert("the identity token names the key and the sign-in's time");
        MethodsOf(tokens.id_token!).Should().Equal(SignInClaims.Passkey);
        AuthTimeOf(tokens.id_token!).Should().Be(signedInAt.ToUnixTimeSeconds());
    }

    [Test]
    public async Task TheTimeOfASignIn_ShouldStayItsOwn_AsTheSignInIsUsed()
    {
        TestLog.Arrange("a player signed in here with a key");
        var (browser, signedInAt) = await SignedInWithAKeyAsync("used-sign-in");

        TestLog.Act("twenty minutes later an app signs in on it, and twenty minutes after that another");
        _clock.Advance(TimeSpan.FromMinutes(20));
        await TokensOfSignInAsync(browser);
        _clock.Advance(TimeSpan.FromMinutes(20));
        var tokens = await TokensOfSignInAsync(browser);

        TestLog.Assert("the tokens still name the sign-in as it was made — each use issued the cookie anew, not the sign-in");
        MethodsOf(tokens.id_token!).Should().Equal(SignInClaims.Passkey);
        AuthTimeOf(tokens.id_token!).Should().Be(signedInAt.ToUnixTimeSeconds());
    }

    [Test]
    public async Task ASignIn_RenewedByAPasswordChange_ShouldKeepHowAndWhenItWasMade()
    {
        TestLog.Arrange("a player signed in here with a key");
        var (browser, signedInAt) = await SignedInWithAKeyAsync("renewed-sign-in");

        TestLog.Act("five minutes later this browser changes the password, which issues its sign-in anew");
        _clock.Advance(TimeSpan.FromMinutes(5));
        (await ChangePasswordAsync(browser, Password, "another-test-passphrase")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var tokens = await TokensOfSignInAsync(browser);

        TestLog.Assert("the sign-in is still the key's, made when it was");
        MethodsOf(tokens.id_token!).Should().Equal(SignInClaims.Passkey);
        AuthTimeOf(tokens.id_token!).Should().Be(signedInAt.ToUnixTimeSeconds());
    }

    [Test]
    public async Task ARefresh_ShouldNameTheSameSignIn()
    {
        TestLog.Arrange("an app holding the tokens of a sign-in with a key");
        var (browser, signedInAt) = await SignedInWithAKeyAsync("refreshed-sign-in");
        var tokens = await TokensOfSignInAsync(browser);

        TestLog.Act("ten minutes later the app refreshes them");
        _clock.Advance(TimeSpan.FromMinutes(10));
        var refresh = await RefreshAsync(CreateClient(), tokens.refresh_token!);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK, await refresh.Content.ReadAsStringAsync());
        var refreshed = (await refresh.Content.ReadFromJsonAsync<TokenResponse>())!;

        TestLog.Assert("the new identity token names the same sign-in");
        MethodsOf(refreshed.id_token!).Should().Equal(SignInClaims.Passkey);
        AuthTimeOf(refreshed.id_token!).Should().Be(signedInAt.ToUnixTimeSeconds());
    }

    [Test]
    public async Task AnAppAskingForASignInAnew_ShouldGetTheSignInPage_ThenItsCode_OfTheNewSignIn()
    {
        TestLog.Arrange("a player signed in here five minutes ago");
        var client = CreateClient();
        var email = UniqueEmail("sign-in-anew");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(TimeSpan.FromMinutes(5));
        var (request, _) = AuthorizationRequest(BffClient.User);

        TestLog.Act("an app asks for a sign-in made anew");
        var authorize = await client.GetAsync($"{request}&prompt=login");

        TestLog.Assert("the sign-in page, returning to the request without asking anew — a new sign-in, then the code");
        authorize.Headers.Location!.AbsolutePath.Should().Be("/login");
        var returnUrl = System.Web.HttpUtility.ParseQueryString(authorize.Headers.Location.Query)["returnUrl"]!;
        returnUrl.Should().StartWith(AuthorizationRequests.Path).And.NotContain("prompt");
        var signedInAnewAt = _clock.GetUtcNow();
        (await PostLoginAsync(client, email, Password, returnUrl)).Headers.Location!.OriginalString.Should().Be(returnUrl);
        (await client.GetAsync(returnUrl)).Headers.Location!.ToString().Should().StartWith(BffClient.User.RedirectUri).And.Contain("code=");
        AuthTimeOf((await TokensOfSignInAsync(client)).id_token!).Should().Be(signedInAnewAt.ToUnixTimeSeconds());
    }

    [TestCase(300, true, TestName = "ASignInOlderThanTheMaxAge_ShouldBeAskedForAgain")]
    [TestCase(900, false, TestName = "ASignInYoungerThanTheMaxAge_ShouldLetTheAppIn")]
    public async Task ASignIn_ShouldBeAskedForAgain_OnlyPastTheMaxAge(int maxAgeSeconds, bool asked)
    {
        TestLog.Arrange("a player signed in here ten minutes ago");
        var client = CreateClient();
        var email = UniqueEmail("max-age");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(TimeSpan.FromMinutes(10));

        TestLog.Act($"an app asks for a sign-in at most {maxAgeSeconds} seconds old");
        var authorize = await client.GetAsync($"{AuthorizationRequest(BffClient.User).Path}&max_age={maxAgeSeconds}");

        TestLog.Assert(asked ? "the sign-in page" : "back to the app with its code");
        authorize.StatusCode.Should().Be(HttpStatusCode.Redirect);
        (authorize.Headers.Location!.IsAbsoluteUri && authorize.Headers.Location.AbsolutePath == "/login").Should().Be(asked);
    }

    /// <summary>
    /// A confirmed player with a key, signed in with it in a browser of its own: the browser and when it signed in. The key
    /// is added in another browser, signed in with the password.
    /// </summary>
    private async Task<(HttpClient Browser, DateTimeOffset SignedInAt)> SignedInWithAKeyAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var accountId = await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var browser = CreateClient();
        var signedInAt = _clock.GetUtcNow();
        (await SignInWithPasskeyAsync(browser, device, accountId)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (browser, signedInAt);
    }

    /// <summary>The methods a token names (<c>amr</c>) — always a JSON array, even of one.</summary>
    private static IEnumerable<string?> MethodsOf(string token)
    {
        var methods = DecodeJwtPayload(token).GetProperty("amr");
        methods.ValueKind.Should().Be(JsonValueKind.Array, "amr is an array even with one method");
        return [.. methods.EnumerateArray().Select(method => method.GetString())];
    }

    /// <summary>When the sign-in a token names was made (<c>auth_time</c>), in seconds since the epoch.</summary>
    private static long AuthTimeOf(string token) => DecodeJwtPayload(token).GetProperty("auth_time").GetInt64();
}
