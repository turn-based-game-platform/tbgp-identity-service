using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Two registrations at once on one nickname or one address, each past the checks before the other writes: the unique
/// index settles the race, and the registration page answers the one that lost as any registration is answered — a taken
/// nickname on the page, a taken address as a free one ("check your email").
/// </summary>
[TestFixture]
public sealed class RegistrationRaceTests : IdentityIntegrationTestBase
{
    private readonly RegistrationsGate _gate = new();

    // The account system runs a validator of its own after its check of the address — the last step before it writes —
    // so both registrations are held there, past every check, until the other is too.
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddScoped<IUserValidator<IdentityUser<Guid>>>(_ => new HeldPastTheChecks(_gate));

    [Test]
    public async Task TwoRegistrationsOfOneNickname_ShouldAnswerTheLoserWithThePagesNicknameError()
    {
        TestLog.Arrange("two registrations of one nickname, each held until the other passed its checks");
        var nickname = UniqueNickname("race");
        var first = UniqueEmail("race-first");
        var second = UniqueEmail("race-second");
        _gate.Arm(first, second);

        TestLog.Act("both at once");
        var answers = await Task.WhenAll(
            RegisterAsync(CreateClient(), first, nickname: nickname),
            RegisterAsync(CreateClient(), second, nickname: nickname));

        TestLog.Assert("one registered; the other is the registration page saying the nickname is taken");
        answers.Should().ContainSingle(answer => answer.StatusCode == HttpStatusCode.Redirect);
        var lost = answers.Single(answer => answer.StatusCode != HttpStatusCode.Redirect);
        var page = await lost.Content.ReadAsStringAsync();
        lost.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        lost.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        page.Should().Contain(DomainErrors.PlayerProfile.NicknameTaken(nickname).Message);
    }

    [Test]
    public async Task TwoRegistrationsOfOneAddress_ShouldAnswerBothAsAnyRegistration()
    {
        TestLog.Arrange("two registrations of one address, each held until the other passed its checks");
        var email = UniqueEmail("race-address");
        _gate.Arm(email);

        TestLog.Act("both at once");
        var answers = await Task.WhenAll(RegisterAsync(CreateClient(), email), RegisterAsync(CreateClient(), email));

        TestLog.Assert("both lead on to \"check your email\" — a taken address says nothing of itself; one account holds it");
        foreach (var answer in answers)
        {
            answer.StatusCode.Should().Be(HttpStatusCode.Redirect, await answer.Content.ReadAsStringAsync());
            answer.Headers.Location!.OriginalString.Should().StartWith("/register/sent");
        }

        using var scope = Factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IAccountService>().FindAccountAsync(email)).Should().NotBeNull();
    }

    /// <summary>
    /// Holds a registration of an armed address until the other armed one has arrived too, or a while: one that waits
    /// before its checks (on a lock the first holds) never arrives, and the first goes on alone.
    /// </summary>
    private sealed class RegistrationsGate
    {
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

        private HashSet<string> _armed = [];
        private TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public void Arm(params string[] emails)
        {
            _armed = new HashSet<string>(emails, StringComparer.OrdinalIgnoreCase);
            _bothArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _arrived = 0;
        }

        public async Task PassAsync(string? email)
        {
            if (email is null || !_armed.Contains(email))
            {
                return;
            }

            if (Interlocked.Increment(ref _arrived) == 2)
            {
                _bothArrived.TrySetResult();
            }

            await Task.WhenAny(_bothArrived.Task, Task.Delay(Patience));
        }
    }

    private sealed class HeldPastTheChecks(RegistrationsGate gate) : IUserValidator<IdentityUser<Guid>>
    {
        public async Task<IdentityResult> ValidateAsync(UserManager<IdentityUser<Guid>> manager, IdentityUser<Guid> user)
        {
            await gate.PassAsync(user.Email);
            return IdentityResult.Success;
        }
    }
}
