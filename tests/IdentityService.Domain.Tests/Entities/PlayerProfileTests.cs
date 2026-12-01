using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

/// <summary>
/// The player aggregate's rules: one profile under its account's id, the nickname (Latin, unique whatever its case) and
/// the display name (any language, kept composed and trimmed, no character that is not text), the statuses, the ban,
/// the deactivation and the confirmation email's cooldown.
/// </summary>
[TestFixture]
public sealed class PlayerProfileTests
{
    /// <summary>The moment a profile is registered at; a later action passes its own.</summary>
    private static readonly DateTime Now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static PlayerProfile NewProfile(string nickname = "Player") =>
        PlayerProfile.Create(Guid.CreateVersion7(), nickname, Now);

    [Test]
    public void Create_ShouldBeTheAccountsPlayer_UnderItsId()
    {
        var accountId = Guid.CreateVersion7();
        var profile = PlayerProfile.Create(accountId, "TestPlayer", Now);

        profile.Id.Should().Be(accountId);
        profile.Nickname.Should().Be("TestPlayer");
        profile.DisplayName.Should().BeNull("a display name is the player's own to give");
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
    public void Nickname_ShouldBeOneWhateverItsCase()
    {
        var profile = NewProfile("Alice");
        profile.NormalizedNickname.Should().Be("ALICE");

        profile.SetNickname("alice.B-2_c");

        profile.Nickname.Should().Be("alice.B-2_c", "the nickname is shown as the player typed it");
        profile.NormalizedNickname.Should().Be("ALICE.B-2_C");
    }

    [TestCase("Аlice", TestName = "SetNickname_WithACyrillicLetter_ShouldFail")] // its first letter Cyrillic, on purpose — gitleaks:allow
    [TestCase("Ali ce", TestName = "SetNickname_WithASpace_ShouldFail")]
    [TestCase("Alice🙂", TestName = "SetNickname_WithAnEmoji_ShouldFail")]
    [TestCase("Alicé", TestName = "SetNickname_WithAnAccentedLetter_ShouldFail")]
    [TestCase("Alice\n", TestName = "SetNickname_WithATrailingNewline_ShouldFail")]
    public void SetNickname_WithACharacterOutsideTheRule_ShouldFail(string nickname)
    {
        var profile = NewProfile("Old");

        var result = profile.SetNickname(nickname);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NicknameInvalid");
        profile.Nickname.Should().Be("Old");
    }

    [Test]
    public void SetNickname_ShouldUpdate()
    {
        var profile = NewProfile("Old");

        var result = profile.SetNickname("New");

        result.IsSuccess.Should().BeTrue();
        profile.Nickname.Should().Be("New");
    }

    [Test]
    public void SetNickname_Empty_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetNickname("");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NicknameEmpty");
    }

    [Test]
    public void SetNickname_ShorterThanThree_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetNickname("ab");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NicknameTooShort");
    }

    [Test]
    public void SetNickname_TooLong_ShouldFail()
    {
        var profile = NewProfile("Old");

        var result = profile.SetNickname(new string('x', 51));

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.NicknameTooLong");
    }

    [Test]
    public void SetDisplayName_ShouldTakeAnyLanguageAndSpaces()
    {
        var profile = NewProfile();

        var result = profile.SetDisplayName("Иван Петров"); // Russian on purpose — gitleaks:allow

        result.IsSuccess.Should().BeTrue();
        profile.DisplayName.Should().Be("Иван Петров"); // gitleaks:allow
    }

    [Test]
    public void SetDisplayName_ShouldKeepTheNameComposed_AndTrimmed()
    {
        // An "e" followed by a combining acute accent is kept as the one composed letter — one name typed two ways is
        // one name. Both are written by their code points: a combining mark in the source would not show.
        var profile = NewProfile();

        var result = profile.SetDisplayName("  Rene" + (char)0x0301 + " Dupont  ");

        result.IsSuccess.Should().BeTrue();
        profile.DisplayName.Should().Be("Ren" + (char)0x00E9 + " Dupont");
    }

    [TestCase("", TestName = "SetDisplayName_Empty_ShouldClearIt")]
    [TestCase("   ", TestName = "SetDisplayName_Blank_ShouldClearIt")]
    [TestCase(null, TestName = "SetDisplayName_None_ShouldClearIt")]
    public void SetDisplayName_WithNoName_ShouldClearIt(string? displayName)
    {
        var profile = NewProfile();
        profile.SetDisplayName("Jane Doe");

        var result = profile.SetDisplayName(displayName);

        result.IsSuccess.Should().BeTrue();
        profile.DisplayName.Should().BeNull();
    }

    [Test]
    public void SetDisplayName_ShouldBeAtMostSixtyFourCharacters_AsItIsKept()
    {
        var profile = NewProfile();
        var longest = new string('x', 64);

        profile.SetDisplayName($"  {longest}  ").IsSuccess.Should().BeTrue("the spaces around are trimmed first");
        profile.SetDisplayName(new string('x', 63) + "e" + (char)0x0301).IsSuccess
            .Should().BeTrue("a decomposed letter counts as the one composed letter it is kept as");
        var tooLong = profile.SetDisplayName(longest + "x");

        tooLong.IsSuccess.Should().BeFalse();
        tooLong.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameTooLong");
        profile.DisplayName.Should().Be(new string('x', 63) + (char)0x00E9, "a refused name changes nothing");
    }

    // The characters are given by their code points: an invisible one in the source would hide what is tested.
    [TestCase(0x0000, TestName = "SetDisplayName_WithANullCharacter_ShouldFail")]
    [TestCase(0x0007, TestName = "SetDisplayName_WithAControlCharacter_ShouldFail")]
    [TestCase(0x000A, TestName = "SetDisplayName_WithALineBreak_ShouldFail")]
    [TestCase(0x007F, TestName = "SetDisplayName_WithADelete_ShouldFail")]
    [TestCase(0x061C, TestName = "SetDisplayName_WithAnArabicLetterMark_ShouldFail")]
    [TestCase(0x200E, TestName = "SetDisplayName_WithALeftToRightMark_ShouldFail")]
    [TestCase(0x200F, TestName = "SetDisplayName_WithARightToLeftMark_ShouldFail")]
    [TestCase(0x202A, TestName = "SetDisplayName_WithALeftToRightEmbedding_ShouldFail")]
    [TestCase(0x202E, TestName = "SetDisplayName_WithARightToLeftOverride_ShouldFail")]
    [TestCase(0x2066, TestName = "SetDisplayName_WithALeftToRightIsolate_ShouldFail")]
    [TestCase(0x2069, TestName = "SetDisplayName_WithAPopDirectionalIsolate_ShouldFail")]
    public void SetDisplayName_WithACharacterThatIsNotText_ShouldFail(int codePoint)
    {
        var profile = NewProfile();
        profile.SetDisplayName("Old Name");

        var result = profile.SetDisplayName($"Jane{(char)codePoint}Doe");

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("PlayerProfile.DisplayNameInvalid");
        profile.DisplayName.Should().Be("Old Name");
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

    // Whatever the account is signed in with ends on this event; a second deactivation, refused, raises none.
    [Test]
    public void Deactivate_ShouldRaiseItsEventOnce_NamingTheAccount()
    {
        var profile = NewProfile();

        profile.Deactivate(Now);
        profile.Deactivate(Now.AddMinutes(1));

        profile.DomainEvents.Should().ContainSingle().Which.Should().Be(new AccountDeactivatedDomainEvent(profile.Id));
    }

    // Only rights that go: a grant raises nothing, nor a revocation from an account that held none.
    [Test]
    public void SetAdmin_ShouldRaiseTheRevocationOnce_WhenTheRightsGo()
    {
        var profile = NewProfile();

        profile.SetAdmin(false);
        profile.SetAdmin(true);
        profile.SetAdmin(true);
        profile.SetAdmin(false);
        profile.SetAdmin(false);

        profile.DomainEvents.Should().ContainSingle().Which.Should().Be(new AdminRightsRevokedDomainEvent(profile.Id));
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
            new EmailConfirmationRequestedDomainEvent(profile.Id, "player@test.com", "token-1", "/connect/authorize"));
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

    [Test]
    public void RequestEmailChange_ShouldSendTheLink_ThenRefuseAnyAddressWithinTheCooldown()
    {
        var profile = NewProfile();
        var cooldown = TimeSpan.FromMinutes(30);

        var first = profile.RequestEmailChange("new@test.com", "token-1", cooldown, Now);
        var second = profile.RequestEmailChange("other@test.com", "token-2", cooldown, Now.AddMinutes(29));
        var later = profile.RequestEmailChange("other@test.com", "token-3", cooldown, Now.Add(cooldown));

        first.IsSuccess.Should().BeTrue();
        second.IsFailure.Should().BeTrue("the cooldown is the account's, whatever the address");
        second.Errors[0].Code.Should().Be("Account.EmailChangeCoolingDown");
        later.IsSuccess.Should().BeTrue();
        profile.DomainEvents.Should().Equal(
            new EmailChangeRequestedDomainEvent(profile.Id, "new@test.com", "token-1"),
            new EmailChangeRequestedDomainEvent(profile.Id, "other@test.com", "token-3"));
    }

    // A taken address sends nothing, yet answers as a free one would: the cooldown starts, and the next request waits.
    [Test]
    public void RequestEmailChangeToTakenAddress_ShouldSendNothing_YetStartTheCooldown()
    {
        var profile = NewProfile();
        var cooldown = TimeSpan.FromMinutes(30);

        var taken = profile.RequestEmailChangeToTakenAddress(cooldown, Now);
        var next = profile.RequestEmailChange("new@test.com", "token-1", cooldown, Now.AddMinutes(1));

        taken.IsSuccess.Should().BeTrue();
        next.IsFailure.Should().BeTrue();
        profile.DomainEvents.Should().BeEmpty();
    }

    // An account the operator gave back: activated, a link setting a new password to the new address, the sign-ins ended.
    [Test]
    public void Recovered_ShouldAskForANewPasswordAtTheNewAddress_AndEndTheSignIns()
    {
        var profile = NewProfile();

        profile.Recovered("new@test.com", "token-1", Now);

        profile.IsActivated.Should().BeTrue();
        profile.DomainEvents.Should().Equal(
            new PasswordResetRequestedDomainEvent(profile.Id, "new@test.com", "token-1", null),
            new AccountCredentialsChangedDomainEvent(profile.Id));
    }

    // Someone tried the account's address: the account is told, once within the cooldown whatever was tried.
    [Test]
    public void AddressAttempted_ShouldTellTheAccount_OnceWithinTheCooldown()
    {
        var profile = NewProfile();
        var cooldown = TimeSpan.FromMinutes(30);

        profile.AddressAttempted(AddressAttempt.Registration, "holder@test.com", cooldown, Now);
        profile.AddressAttempted(AddressAttempt.EmailChange, "holder@test.com", cooldown, Now.AddMinutes(29));
        profile.AddressAttempted(AddressAttempt.EmailChange, "holder@test.com", cooldown, Now.Add(cooldown));

        profile.DomainEvents.Should().Equal(
            new AddressAttemptedDomainEvent(profile.Id, "holder@test.com", AddressAttempt.Registration),
            new AddressAttemptedDomainEvent(profile.Id, "holder@test.com", AddressAttempt.EmailChange));
    }

    [Test]
    public void EmailChanged_ShouldTellThePreviousAddress_TheNewOneMasked_AndEndTheSignIns()
    {
        var profile = NewProfile();

        var (revert, token) = EmailChangeRevert.Issue(profile.Id, "old@test.com", [], Now, TimeSpan.FromDays(7));

        profile.EmailChanged("old@test.com", "newcomer@test.com", revert, token);

        profile.DomainEvents.Should().Equal(
            new EmailChangedDomainEvent(profile.Id, "old@test.com", "n•••@test.com", revert.Id, token),
            new AccountCredentialsChangedDomainEvent(profile.Id));
    }
}
