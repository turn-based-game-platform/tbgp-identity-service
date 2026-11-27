using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

[TestFixture]
public sealed class PlayerProfileTests
{
    /// <summary>The moment a profile is registered at; a later action passes its own.</summary>
    private static readonly DateTime Now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static PlayerProfile NewProfile(string displayName = "Player") =>
        PlayerProfile.Create(Guid.CreateVersion7(), displayName, Now);

    [Test]
    public void Create_ShouldSetFields()
    {
        var userId = Guid.CreateVersion7();
        var profile = PlayerProfile.Create(userId, "TestPlayer", Now);

        profile.UserId.Should().Be(userId);
        profile.DisplayName.Should().Be("TestPlayer");
        profile.IsBanned.Should().BeFalse();
        profile.RegisteredAtUtc.Should().Be(Now);
    }

    [Test]
    public void Status_ShouldPutADeactivationAboveABan_AndABanAboveAPendingActivation()
    {
        var pending = NewProfile();
        pending.IsActivated.Should().BeFalse("a new account waits for its e-mail to be confirmed");
        pending.Status.Should().Be(PlayerStatus.Pending);
        pending.Ban(Guid.CreateVersion7(), "Spam", Now);
        pending.Status.Should().Be(PlayerStatus.Banned);

        var profile = NewProfile();
        profile.Activate();
        profile.Status.Should().Be(PlayerStatus.Active);

        profile.Ban(Guid.CreateVersion7(), "Griefing", Now);
        profile.Status.Should().Be(PlayerStatus.Banned);

        profile.Deactivate(Now);
        profile.Status.Should().Be(PlayerStatus.Deactivated);
    }

    [Test]
    public void Activate_ShouldActivate_AndChangeNothingTheSecondTime()
    {
        var profile = NewProfile();

        profile.Activate();
        profile.Activate();

        profile.IsActivated.Should().BeTrue();
        profile.Status.Should().Be(PlayerStatus.Active);
    }

    [Test]
    public void DisplayName_ShouldBeOneNameWhateverItsCase()
    {
        var profile = NewProfile("Alice");
        profile.NormalizedDisplayName.Should().Be("ALICE");

        profile.SetDisplayName("alice.B-2_c");

        profile.DisplayName.Should().Be("alice.B-2_c", "the name is shown as the player typed it");
        profile.NormalizedDisplayName.Should().Be("ALICE.B-2_C");
    }

    [TestCase("Аlice", TestName = "a Cyrillic letter")] // its first letter Cyrillic, on purpose — gitleaks:allow
    [TestCase("Ali ce", TestName = "a space")]
    [TestCase("Alice🙂", TestName = "an emoji")]
    [TestCase("Alicé", TestName = "an accented letter")]
    [TestCase("Alice\n", TestName = "a trailing newline")]
    public void SetDisplayName_WithACharacterOutsideTheRule_ShouldFail(string displayName)
    {
        var profile = NewProfile("Old");

        var result = profile.SetDisplayName(displayName);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameInvalid");
        profile.DisplayName.Should().Be("Old");
    }

    [Test]
    public void SetDisplayName_ShouldUpdate()
    {
        var profile = NewProfile("Old");

        var result = profile.SetDisplayName("New");

        result.IsSuccess.Should().BeTrue();
        profile.DisplayName.Should().Be("New");
    }

    [Test]
    public void SetDisplayName_Empty_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetDisplayName("");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameEmpty");
    }

    [Test]
    public void SetDisplayName_ShorterThanThree_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetDisplayName("ab");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameTooShort");
    }

    [Test]
    public void SetDisplayName_TooLong_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetDisplayName(new string('x', 51));

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameTooLong");
    }

    [Test]
    public void Ban_ShouldSetFields()
    {
        var profile = NewProfile();
        var adminId = Guid.CreateVersion7();

        var result = profile.Ban(adminId, "Griefing", Now.AddMinutes(1));

        result.IsSuccess.Should().BeTrue();
        profile.IsBanned.Should().BeTrue();
        profile.BanReason.Should().Be("Griefing");
        profile.BannedByAdminId.Should().Be(adminId);
        profile.BannedAtUtc.Should().Be(Now.AddMinutes(1));
    }

    [Test]
    public void Ban_AlreadyBanned_ShouldFail()
    {
        var profile = NewProfile();
        profile.Ban(Guid.CreateVersion7(), "First", Now);

        var result = profile.Ban(Guid.CreateVersion7(), "Second", Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.AlreadyBanned");
    }

    [Test]
    public void Unban_ShouldClearBan()
    {
        var profile = NewProfile();
        profile.Ban(Guid.CreateVersion7(), "Griefing", Now);

        var result = profile.Unban(Now.AddMinutes(2));

        result.IsSuccess.Should().BeTrue();
        profile.IsBanned.Should().BeFalse();
        profile.UnbannedAtUtc.Should().Be(Now.AddMinutes(2));
    }

    [Test]
    public void Unban_NotBanned_ShouldFail()
    {
        var profile = NewProfile();

        var result = profile.Unban(Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NotBanned");
    }

    [Test]
    public void SetAvatar_ShouldPointTheProfileAtTheVersion()
    {
        var profile = NewProfile();

        profile.SetAvatar("0123456789abcdef");

        profile.AvatarVersion.Should().Be("0123456789abcdef");
    }

    [Test]
    public void Deactivate_ShouldSetFlags()
    {
        var profile = NewProfile();

        var result = profile.Deactivate(Now.AddMinutes(3));

        result.IsSuccess.Should().BeTrue();
        profile.IsDeleted.Should().BeTrue();
        profile.DeletedAtUtc.Should().Be(Now.AddMinutes(3));
    }

    [Test]
    public void Deactivate_AlreadyDeactivated_ShouldFail()
    {
        var profile = NewProfile();
        profile.Deactivate(Now);

        var result = profile.Deactivate(Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.AlreadyDeactivated");
    }

    [Test]
    public void Reactivate_ShouldClearFlag()
    {
        var profile = NewProfile();
        profile.Deactivate(Now);

        var result = profile.Reactivate();

        result.IsSuccess.Should().BeTrue();
        profile.IsDeleted.Should().BeFalse();
        profile.DeletedAtUtc.Should().BeNull();
    }

    [Test]
    public void Reactivate_NotDeactivated_ShouldFail()
    {
        var profile = NewProfile();

        var result = profile.Reactivate();

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NotDeactivated");
    }

    [Test]
    public void RequestEmailConfirmation_ShouldRaiseTheEvent_AndRefuseAnotherWithinTheCooldown()
    {
        var profile = NewProfile();
        var cooldown = TimeSpan.FromMinutes(1);

        var first = profile.RequestEmailConfirmation("player@test.com", "token-1", "/connect/authorize", cooldown, Now);
        var second = profile.RequestEmailConfirmation("player@test.com", "token-2", "/connect/authorize", cooldown, Now.AddSeconds(59));

        first.IsSuccess.Should().BeTrue();
        second.Errors[0].Code.Should().Be("PlayerProfile.ConfirmationEmailCoolingDown");
        profile.IsConfirmationEmailCoolingDown(cooldown, Now.AddSeconds(59)).Should().BeTrue();
        profile.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new EmailConfirmationRequestedDomainEvent(profile.UserId, "player@test.com", "token-1", "/connect/authorize"));
    }

    [Test]
    public void RequestEmailConfirmation_OnceTheCooldownIsOver_ShouldGoOutAgain()
    {
        var profile = NewProfile();
        var cooldown = TimeSpan.FromMinutes(1);

        profile.RequestEmailConfirmation("player@test.com", "token-1", null, cooldown, Now);
        var again = profile.RequestEmailConfirmation("player@test.com", "token-2", null, cooldown, Now.Add(cooldown));

        again.IsSuccess.Should().BeTrue();
        profile.IsConfirmationEmailCoolingDown(cooldown, Now.Add(cooldown).AddSeconds(59)).Should().BeTrue("the second email starts it again");
        profile.DomainEvents.Should().HaveCount(2);
    }
}
