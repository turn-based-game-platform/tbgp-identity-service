using System.Globalization;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The guards against guessing passwords and flooding: the account lockout (answered as a wrong password, so it
/// reveals nothing), the attempt limits per client address (429 with <c>Retry-After</c> and a page — sign-in on
/// its own, registration together with requests for the confirmation email again), and an unknown address
/// costing a password hash like a known one. This fixture runs small limits; each test connects from its own
/// address, so their attempts never add up.
/// </summary>
[TestFixture]
public sealed class SignInProtectionTests : IdentityIntegrationTestBase
{
    private const int SignInLimit = 7;
    private const int RegistrationLimit = 2;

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
    public async Task SignIn_AfterTooManyWrongPasswords_ShouldLockTheAccount_AndAnswerAsAWrongPassword()
    {
        TestLog.Arrange("a confirmed player");
        var client = CreateClient(NextAddress());
        var email = UniqueEmail("lockout");
        await RegisterAndConfirmAsync(client, email);

        TestLog.Act("five wrong passwords, then the right one");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await PostLoginAsync(client, email, "WrongPassword")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var response = await PostLoginAsync(client, email, "Password123");

        TestLog.Assert("refused exactly like a wrong password: the account is locked");
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.InvalidCredentials().Message);
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        (await users.IsLockedOutAsync((await users.FindByEmailAsync(email))!)).Should().BeTrue();
    }

    [Test]
    public async Task SignIn_TooOften_ShouldBeRefusedWithRetryAfter_ForThatAddressOnly()
    {
        TestLog.Arrange($"{SignInLimit} sign-in attempts from one address");
        var client = CreateClient(NextAddress());
        for (var attempt = 0; attempt < SignInLimit; attempt++)
        {
            (await PostLoginAsync(client, UniqueEmail("guess"), "Password123")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("one more");
        var response = await PostLoginAsync(client, UniqueEmail("guess"), "Password123");

        TestLog.Assert("429 with Retry-After and a page; another address still gets in");
        await ShouldBeTooManyAttemptsAsync(response);
        (await PostLoginAsync(CreateClient(NextAddress()), UniqueEmail("guess"), "Password123"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "the limit is per client address");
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
    public async Task SignIn_WithAnUnknownAddress_ShouldStillVerifyAPassword()
    {
        var before = _hasher.Verifications;

        await PostLoginAsync(CreateClient(NextAddress()), UniqueEmail("unknown"), "Password123");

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
