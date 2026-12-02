using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// An address another account holds: whoever registers with it, or asks to change their own address to it, is answered as
/// for a free address — nothing tells them it is taken — and the account holding it is told by an email to its address
/// that someone tried, at most once within the cooldown, whatever the attempt. The accounts told are those a password reset
/// serves (a player, not banned): the email's advice is to sign in or set a new password.
/// </summary>
[TestFixture]
public sealed class AddressAttemptTests : IdentityIntegrationTestBase
{
    /// <summary>The service's clock: a test moves it past the email's cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [TestCase(true, TestName = "ARegistration_WithAnAddressAConfirmedAccountHolds_ShouldBeAnsweredAsAFreeOne_AndTellItsHolder")]
    [TestCase(false, TestName = "ARegistration_WithAnAddressAnUnconfirmedAccountHolds_ShouldBeAnsweredAsAFreeOne_AndTellItsHolder")]
    public async Task ARegistration_WithATakenAddress_ShouldBeAnsweredAsAFreeOne_AndTellItsHolder(bool confirmed)
    {
        TestLog.Arrange(confirmed
            ? "an account holding an address"
            : "an account holding an address it never confirmed — someone may have registered it before its owner");
        var email = UniqueEmail("held");
        var holderId = await HolderAsync(email, confirmed);

        TestLog.Act("someone registers the address again, spelled in capitals, under a nickname of their own");
        var response = await RegisterAsync(CreateClient(), email.ToUpperInvariant(), nickname: UniqueNickname("late"));

        TestLog.Assert("the answer a free address gets: on to \"check your email\"");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.OriginalString.Should().Be("/register/sent");

        TestLog.Assert("no account is made and no confirmation goes out; the holder is told at the address it registered");
        (await QueuedConfirmationEmailsAsync(email.ToUpperInvariant())).Should().BeEmpty();
        (await QueuedConfirmationEmailsAsync(email)).Should().ContainSingle("only the holder's own registration sent one");
        (await NoticesToAsync(holderId)).Should().ContainSingle()
            .Which.Should().Match<AddressAttemptNoticeRequestedEvent>(e => e.Email == email && e.Attempt == AddressAttempt.Registration);
    }

    [Test]
    public async Task AChange_ToAnAddressAnotherAccountHolds_ShouldTellItsHolder()
    {
        TestLog.Arrange("an account holding an address, and a player signed in here");
        var email = UniqueEmail("held");
        var holderId = await HolderAsync(email, confirmed: true);
        var player = await SignedInAsync("asks");

        TestLog.Act("the player asks to change their address to it, spelled in capitals");
        var asked = await ChangeEmailAsync(player, email.ToUpperInvariant());

        TestLog.Assert("the answer a free address gets, no link goes to the address — and its holder is told");
        asked.StatusCode.Should().Be(HttpStatusCode.Redirect, await asked.Content.ReadAsStringAsync());
        asked.Headers.Location!.OriginalString.Should().Be("/account/email?sent=true");
        (await OutboxEventsAsync<EmailChangeRequestedEvent>()).Should()
            .NotContain(e => string.Equals(e.Email, email, StringComparison.OrdinalIgnoreCase));
        (await NoticesToAsync(holderId)).Should().ContainSingle()
            .Which.Should().Match<AddressAttemptNoticeRequestedEvent>(e => e.Email == email && e.Attempt == AddressAttempt.EmailChange);
    }

    [Test]
    public async Task TheHolder_ShouldBeToldOnceWithinTheCooldown_WhateverTheAttempt()
    {
        TestLog.Arrange("an account holding an address, and a player signed in here");
        var email = UniqueEmail("held");
        var holderId = await HolderAsync(email, confirmed: true);
        var player = await SignedInAsync("asks");

        TestLog.Act("the address is registered, registered again, asked for by the player — then registered once the cooldown is over");
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await ChangeEmailAsync(player, email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.AddressAttemptEmailCooldown + TimeSpan.FromSeconds(1));
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("one email within the cooldown, whatever was tried; another after it");
        (await NoticesToAsync(holderId)).Select(e => e.Attempt).Should().Equal(AddressAttempt.Registration, AddressAttempt.Registration);
    }

    [TestCase(true, TestName = "ABannedHolder_ShouldBeToldNothing_TheAnswerTheSame")]
    [TestCase(false, TestName = "ADeactivatedHolder_ShouldBeToldNothing_TheAnswerTheSame")]
    public async Task AHolderAResetDoesNotServe_ShouldBeToldNothing_TheAnswerTheSame(bool banned)
    {
        TestLog.Arrange(banned ? "a banned account holding an address" : "a closed account holding an address");
        var email = UniqueEmail("held");
        var holderId = await HolderAsync(email, confirmed: true);
        await ShutOutAsync(holderId, banned);

        TestLog.Act("someone registers the address");
        var response = await RegisterAsync(CreateClient(), email);

        TestLog.Assert("the answer a free address gets; the holder is told nothing — signing in or a reset would not help it");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.OriginalString.Should().Be("/register/sent");
        (await NoticesToAsync(holderId)).Should().BeEmpty();
    }

    [Test]
    public void ACooldownOfNoLength_ShouldStopTheStart_NamingItsKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:AddressAttemptEmailCooldown", "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:AddressAttemptEmailCooldown must be positive"));
    }

    /// <summary>An account holding <paramref name="email"/> — confirmed or only registered; returns its id.</summary>
    private async Task<Guid> HolderAsync(string email, bool confirmed)
    {
        if (confirmed)
        {
            return await RegisterAndConfirmAsync(CreateClient(), email);
        }

        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (await QueuedConfirmationEmailsAsync(email)).Single().UserId;
    }

    /// <summary>A confirmed player signed in here, under an address of its own.</summary>
    private async Task<HttpClient> SignedInAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return client;
    }

    /// <summary>Bans the account, in the name of an admin account, or closes it — straight in the database.</summary>
    private async Task ShutOutAsync(Guid accountId, bool banned)
    {
        var adminId = await CreateBareAccountAsync("banning-admin");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var profile = db.PlayerProfiles.Single(p => p.Id == accountId);
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        (banned ? profile.Ban(adminId, "Spam", nowUtc) : profile.Deactivate(nowUtc)).IsSuccess.Should().BeTrue();
        await db.SaveChangesAsync();
    }

    /// <summary>The emails telling an account someone tried its address, oldest first, as their outbox messages.</summary>
    private async Task<List<AddressAttemptNoticeRequestedEvent>> NoticesToAsync(Guid accountId) =>
        [.. (await OutboxEventsAsync<AddressAttemptNoticeRequestedEvent>()).Where(e => e.UserId == accountId)];
}
