using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

[TestFixture]
public sealed class PlayerProfileTests
{
    [Test]
    public void Create_ShouldSetFields()
    {
        var userId = Guid.CreateVersion7();
        var profile = PlayerProfile.Create(userId, "TestPlayer");

        profile.UserId.Should().Be(userId);
        profile.DisplayName.Should().Be("TestPlayer");
        profile.IsBanned.Should().BeFalse();
        profile.RegisteredAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
    }

    [Test]
    public void Status_ShouldPutADeactivationAboveABan_AndABanAboveAPendingActivation()
    {
        var pending = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        pending.IsActivated.Should().BeFalse("a new account waits for its e-mail to be confirmed");
        pending.Status.Should().Be(PlayerStatus.Pending);
        pending.Ban(Guid.CreateVersion7(), "Spam");
        pending.Status.Should().Be(PlayerStatus.Banned);

        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        profile.Activate();
        profile.Status.Should().Be(PlayerStatus.Active);

        profile.Ban(Guid.CreateVersion7(), "Griefing");
        profile.Status.Should().Be(PlayerStatus.Banned);

        profile.Deactivate();
        profile.Status.Should().Be(PlayerStatus.Deactivated);
    }

    [Test]
    public void Activate_ShouldActivate_AndChangeNothingTheSecondTime()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        profile.Activate();
        profile.Activate();

        profile.IsActivated.Should().BeTrue();
        profile.Status.Should().Be(PlayerStatus.Active);
    }

    [Test]
    public void DisplayName_ShouldBeOneNameWhateverItsCase()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Alice");
        profile.NormalizedDisplayName.Should().Be("ALICE");

        profile.SetDisplayName("alice.B-2_c");

        profile.DisplayName.Should().Be("alice.B-2_c", "the name is shown as the player typed it");
        profile.NormalizedDisplayName.Should().Be("ALICE.B-2_C");
    }

    [TestCase("Аlice", TestName = "a Cyrillic letter")]
    [TestCase("Ali ce", TestName = "a space")]
    [TestCase("Alice🙂", TestName = "an emoji")]
    [TestCase("Alicé", TestName = "an accented letter")]
    [TestCase("Alice\n", TestName = "a trailing newline")]
    public void SetDisplayName_WithACharacterOutsideTheRule_ShouldFail(string displayName)
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Old");

        var result = profile.SetDisplayName(displayName);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameInvalid");
        profile.DisplayName.Should().Be("Old");
    }

    [Test]
    public void SetDisplayName_ShouldUpdate()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Old");

        var result = profile.SetDisplayName("New");

        result.IsSuccess.Should().BeTrue();
        profile.DisplayName.Should().Be("New");
    }

    [Test]
    public void SetDisplayName_Empty_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Old");

        var result = profile.SetDisplayName("");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameEmpty");
    }

    [Test]
    public void SetDisplayName_ShorterThanThree_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Old");

        var result = profile.SetDisplayName("ab");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameTooShort");
    }

    [Test]
    public void SetDisplayName_TooLong_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Old");

        var result = profile.SetDisplayName(new string('x', 51));

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameTooLong");
    }

    [Test]
    public void Ban_ShouldSetFields()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        var adminId = Guid.CreateVersion7();

        var result = profile.Ban(adminId, "Griefing");

        result.IsSuccess.Should().BeTrue();
        profile.IsBanned.Should().BeTrue();
        profile.BanReason.Should().Be("Griefing");
        profile.BannedByAdminId.Should().Be(adminId);
        profile.BannedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
    }

    [Test]
    public void Ban_AlreadyBanned_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        profile.Ban(Guid.CreateVersion7(), "First");

        var result = profile.Ban(Guid.CreateVersion7(), "Second");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.AlreadyBanned");
    }

    [Test]
    public void Unban_ShouldClearBan()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        profile.Ban(Guid.CreateVersion7(), "Griefing");

        var result = profile.Unban();

        result.IsSuccess.Should().BeTrue();
        profile.IsBanned.Should().BeFalse();
        profile.UnbannedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
    }

    [Test]
    public void Unban_NotBanned_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        var result = profile.Unban();

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NotBanned");
    }

    [Test]
    public void SetAvatar_ShouldPointTheProfileAtTheVersion()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        profile.SetAvatar("0123456789abcdef");

        profile.AvatarVersion.Should().Be("0123456789abcdef");
    }

    [Test]
    public void Deactivate_ShouldSetFlags()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        var result = profile.Deactivate();

        result.IsSuccess.Should().BeTrue();
        profile.IsDeleted.Should().BeTrue();
        profile.DeletedAtUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
    }

    [Test]
    public void Deactivate_AlreadyDeactivated_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        profile.Deactivate();

        var result = profile.Deactivate();

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.AlreadyDeactivated");
    }

    [Test]
    public void Reactivate_ShouldClearFlag()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        profile.Deactivate();

        var result = profile.Reactivate();

        result.IsSuccess.Should().BeTrue();
        profile.IsDeleted.Should().BeFalse();
        profile.DeletedAtUtc.Should().BeNull();
    }

    [Test]
    public void Reactivate_NotDeactivated_ShouldFail()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        var result = profile.Reactivate();

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NotDeactivated");
    }

    [Test]
    public void RequestEmailConfirmation_ShouldRaiseTheEvent_AndRefuseAnotherWithinTheCooldown()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");
        var cooldown = TimeSpan.FromMinutes(1);

        var first = profile.RequestEmailConfirmation("player@test.com", "token-1", "/connect/authorize", cooldown);
        var second = profile.RequestEmailConfirmation("player@test.com", "token-2", "/connect/authorize", cooldown);

        first.IsSuccess.Should().BeTrue();
        second.Errors[0].Code.Should().Be("PlayerProfile.ConfirmationEmailCoolingDown");
        profile.IsConfirmationEmailCoolingDown(cooldown).Should().BeTrue();
        profile.DomainEvents.Should().ContainSingle().Which.Should().Be(
            new EmailConfirmationRequestedDomainEvent(profile.UserId, "player@test.com", "token-1", "/connect/authorize"));
    }

    [Test]
    public void RequestEmailConfirmation_PastTheCooldown_ShouldGoOutAgain()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Player");

        profile.RequestEmailConfirmation("player@test.com", "token-1", null, TimeSpan.Zero);
        var again = profile.RequestEmailConfirmation("player@test.com", "token-2", null, TimeSpan.Zero);

        again.IsSuccess.Should().BeTrue();
        profile.DomainEvents.Should().HaveCount(2);
    }
}
