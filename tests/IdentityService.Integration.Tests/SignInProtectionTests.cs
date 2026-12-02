using System.Globalization;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The guards against guessing passwords and flooding beside the lockout of a pair (<see cref="PasswordLockoutTests"/>):
/// the attempt limits per client network — an IPv4 address, an IPv6 /64 (429 with <c>Retry-After</c> and a page — sign-in
/// together with the password change and reset and the e-mail change, registration together with requests for the
/// confirmation email again and for a reset link) — and an unknown address costing a password hash like a known one. This
/// fixture runs small limits; each test connects from a network of its own, so their attempts never add up.
/// </summary>
[TestFixture]
public sealed class SignInProtectionTests : IdentityIntegrationTestBase
{
    private const int SignInLimit = 7;
    private const int RegistrationLimit = 2;
    private const string NewPassword = "another-test-passphrase";

    private static int _lastAddress;
    private readonly CountingPasswordHasher _hasher = new();

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:SignInLimit:PermitLimit", SignInLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("Auth:RegistrationLimit:PermitLimit", RegistrationLimit.ToString(CultureInfo.InvariantCulture));
    }

    protected override void ConfigureTestServices(IServiceCollection services)
        => services.AddSingleton<IPasswordHasher<IdentityUser<Guid>>>(_hasher);

    [Test]
    public async Task SignIn_TooOften_ShouldBeRefusedWithRetryAfter_ForThatAddressOnly()
    {
        TestLog.Arrange($"{SignInLimit} sign-in attempts from one address");
        var client = CreateClient(NextAddress());
        for (var attempt = 0; attempt < SignInLimit; attempt++)
        {
            (await PostLoginAsync(client, UniqueEmail("guess"), Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more");
        var response = await PostLoginAsync(client, UniqueEmail("guess"), Password);

        TestLog.Assert("429 with Retry-After and a page; another address still gets in");
        await ShouldBeTooManyAttemptsAsync(response);
        (await PostLoginAsync(CreateClient(NextAddress()), UniqueEmail("guess"), Password))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "the limit is per client network");
    }

    [Test]
    public async Task SignIn_TooOftenFromOneIPv6Network_ShouldBeRefused_WhateverAddressItTakes()
    {
        TestLog.Arrange($"{SignInLimit} sign-in attempts, each from another address of one /64");
        var network = $"2001:db8:{Interlocked.Increment(ref _lastAddress):x}:1";
        for (var attempt = 1; attempt <= SignInLimit; attempt++)
        {
            (await PostLoginAsync(CreateClient($"{network}::{attempt:x}"), UniqueEmail("guess"), Password))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more, from yet another address of it");
        var response = await PostLoginAsync(CreateClient($"{network}::ffff"), UniqueEmail("guess"), Password);

        TestLog.Assert("429: a client takes any address of its /64, so the /64 is counted as one");
        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task PasswordChange_ShouldShareTheSignInLimit()
    {
        TestLog.Arrange($"a sign-in and {SignInLimit - 1} changes of the password from one address");
        var client = CreateClient(NextAddress());
        var email = UniqueEmail("change-limit");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        for (var attempt = 1; attempt < SignInLimit; attempt++)
        {
            (await ChangePasswordAsync(client, Password, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more");
        var response = await ChangePasswordAsync(client, Password, Password);

        TestLog.Assert("429 with Retry-After and a page");
        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task EmailChange_ShouldShareTheSignInLimit()
    {
        TestLog.Arrange($"a sign-in and {SignInLimit - 1} requests of a new address from one address");
        var client = CreateClient(NextAddress());
        var email = UniqueEmail("email-limit");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        for (var attempt = 1; attempt < SignInLimit; attempt++)
        {
            (await ChangeEmailAsync(client, email)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more");
        var response = await ChangeEmailAsync(client, email);

        TestLog.Assert("429 with Retry-After and a page");
        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task Registration_AndResend_ShouldShareOneLimit()
    {
        var client = CreateClient(NextAddress());
        (await RegisterAsync(client, UniqueEmail("first"))).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await SubmitFormAsync(client, "/register/sent", "/resend-confirmation", ("email", UniqueEmail("again"))))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);

        var response = await RegisterAsync(client, UniqueEmail("third"));

        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task ForgotPassword_ShouldShareTheRegistrationsLimit()
    {
        // Each sends an email to an address the visitor names: the same flood, the same limit.
        var client = CreateClient(NextAddress());
        (await RegisterAsync(client, UniqueEmail("first"))).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await ForgotPasswordAsync(client, UniqueEmail("forgot"))).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var response = await ForgotPasswordAsync(client, UniqueEmail("forgot-again"));

        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task ResetPassword_ShouldShareTheSignInLimit()
    {
        TestLog.Arrange($"a reset link, and {SignInLimit} refused passwords posted to it from one address");
        var client = CreateClient(NextAddress());
        var email = UniqueEmail("reset-limit");
        await RegisterAndConfirmAsync(client, email);
        (await ForgotPasswordAsync(client, email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        for (var attempt = 0; attempt < SignInLimit; attempt++)
        {
            (await ResetPasswordAsync(client, link, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more");
        var response = await ResetPasswordAsync(client, link, NewPassword);

        TestLog.Assert("429 with Retry-After and a page");
        await ShouldBeTooManyAttemptsAsync(response);
    }

    [Test]
    public async Task SignIn_WithAnUnknownAddress_ShouldStillVerifyAPassword()
    {
        var before = _hasher.Verifications;

        await PostLoginAsync(CreateClient(NextAddress()), UniqueEmail("unknown"), Password);

        (_hasher.Verifications - before).Should().Be(1, "an unknown address costs the same hash as a known one");
    }

    private static string NextAddress() => $"10.0.0.{Interlocked.Increment(ref _lastAddress)}";

    private static async Task ShouldBeTooManyAttemptsAsync(HttpResponseMessage response)
    {
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests, page);
        response.Headers.RetryAfter!.Delta.Should().BePositive();
        page.Should().Contain("Too many attempts");
    }

    /// <summary>The real hasher, counting how often a password is checked.</summary>
    private sealed class CountingPasswordHasher : IPasswordHasher<IdentityUser<Guid>>
    {
        private readonly PasswordHasher<IdentityUser<Guid>> _inner = new();
        private int _verifications;

        public int Verifications => _verifications;

        public string HashPassword(IdentityUser<Guid> user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(IdentityUser<Guid> user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref _verifications);
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
