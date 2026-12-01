using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// A player — the person of an account in the games: one per account, under the account's own id (the subject of its
/// tokens), so every service names a player by the one id it knows.
/// </summary>
public sealed class PlayerProfile : AggregateRoot<Guid>, IAuditable, ISoftDeletable
{
    /// <summary>The longest ban reason an admin may give — the validator's limit and the column's.</summary>
    public const int MaxBanReasonLength = 500;

    /// <summary>The @-name every other player knows the player by (<see cref="Nicknames"/>).</summary>
    public string Nickname { get; private set; } = null!;

    /// <summary>The nickname as it is unique and ordered — whatever its case (<see cref="Nicknames.Normalize"/>).</summary>
    public string NormalizedNickname { get; private set; } = null!;

    /// <summary>The player's own name, optional (<see cref="DisplayNames"/>): personal data, never logged.</summary>
    public string? DisplayName { get; private set; }

    /// <summary>The version of the avatar's images; null without an avatar.</summary>
    public string? AvatarVersion { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }

    public bool IsBanned { get; private set; }
    public string? BanReason { get; private set; }
    public Guid? BannedByAdminId { get; private set; }
    public DateTime? BannedAtUtc { get; private set; }
    public DateTime? UnbannedAtUtc { get; private set; }

    /// <summary>
    /// Whether the player held the admin role at their last sign-in — the admin badge other players see. The
    /// role lives in the account system; the sign-in flow keeps this copy up to date (<see cref="SetAdmin"/>).
    /// </summary>
    public bool IsAdmin { get; private set; }

    /// <summary>
    /// When the last confirmation email was requested for this account. At most one goes out within the cooldown
    /// (<see cref="RequestEmailConfirmation"/>): anyone who knows an address could otherwise flood it — and kill
    /// its links, since every new email invalidates the ones before.
    /// </summary>
    public DateTime? ConfirmationEmailRequestedAtUtc { get; private set; }

    /// <summary>
    /// When the last password reset email was requested for this account. At most one goes out within the cooldown
    /// (<see cref="RequestPasswordReset"/>): anyone who knows an address could otherwise flood it.
    /// </summary>
    public DateTime? PasswordResetEmailRequestedAtUtc { get; private set; }

    /// <summary>
    /// When the account last asked for the link that changes its e-mail address. At most one such request counts within
    /// the cooldown (<see cref="RequestEmailChange"/>) — each sends an email, from a budget the provider keeps small.
    /// </summary>
    public DateTime? EmailChangeEmailRequestedAtUtc { get; private set; }

    /// <summary>
    /// When the account was last told that someone tried to take its address. At most one such email within the cooldown
    /// (<see cref="AddressAttempted"/>): anyone who knows the address could try it again and again.
    /// </summary>
    public DateTime? AddressAttemptEmailRequestedAtUtc { get; private set; }

    /// <summary>
    /// When the account last asked to change its passkeys — at most one email within the cooldown
    /// (<see cref="RequestPasskeyAddition"/>, <see cref="RequestPasskeyRemoval"/>).
    /// </summary>
    public DateTime? PasskeyChangeRequestedAtUtc { get; private set; }

    /// <summary>
    /// The change of the passkeys asked and not done yet — the one an emailed link may carry out: a new request replaces it
    /// (the earlier link stops working), and carrying it out ends it (the link works once).
    /// </summary>
    public Guid? PasskeyChangeRequestId { get; private set; }

    /// <summary>
    /// Whether the account is activated — until then other players do not see it at all (anyone can register an
    /// account under any name). The account system owns the fact (a confirmed e-mail); this copy, set once by
    /// <see cref="Activate"/> in the same transaction, lets a player list filter and index on the profile's own row.
    /// </summary>
    public bool IsActivated { get; private set; }

    // ISoftDeletable — account deactivation (set via Deactivate/Reactivate). A global query
    // filter hides deactivated profiles from reads; the login gate checks the flag explicitly
    // (bypassing the filter) so a deactivated player cannot sign in. Distinct from a ban: ban is
    // moderation (visible, admin-driven), deactivation is account lifecycle (hidden).
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    /// <summary>
    /// Where the account stands, as the admin registry shows and filters it: a deactivation outranks a ban, a ban
    /// outranks a pending activation.
    /// </summary>
    public PlayerStatus Status =>
        IsDeleted ? PlayerStatus.Deactivated
        : IsBanned ? PlayerStatus.Banned
        : !IsActivated ? PlayerStatus.Pending
        : PlayerStatus.Active;

    public DateTime CreatedAtUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }

    private PlayerProfile() { }

    private PlayerProfile(Guid accountId, string nickname, DateTime registeredAtUtc) : base(accountId)
    {
        Nickname = nickname;
        NormalizedNickname = Nicknames.Normalize(nickname);
        RegisteredAtUtc = registeredAtUtc;
    }

    /// <summary>A new account's player, under the account's id — not activated until its e-mail is confirmed.</summary>
    public static PlayerProfile Create(Guid accountId, string nickname, DateTime registeredAtUtc)
    {
        return new PlayerProfile(accountId, nickname, registeredAtUtc);
    }

    public Result SetNickname(string nickname)
    {
        if (string.IsNullOrWhiteSpace(nickname))
        {
            return DomainErrors.PlayerProfile.NicknameEmpty();
        }

        if (nickname.Length < Nicknames.MinLength)
        {
            return DomainErrors.PlayerProfile.NicknameTooShort(nickname.Length);
        }

        if (nickname.Length > Nicknames.MaxLength)
        {
            return DomainErrors.PlayerProfile.NicknameTooLong(nickname.Length);
        }

        if (!Nicknames.HasAllowedCharacters(nickname))
        {
            return DomainErrors.PlayerProfile.NicknameInvalid();
        }

        Nickname = nickname;
        NormalizedNickname = Nicknames.Normalize(nickname);
        return Result.Success();
    }

    /// <summary>Sets the player's own name as <see cref="DisplayNames.Normalize"/> keeps it; a blank one clears it.</summary>
    public Result SetDisplayName(string? displayName)
    {
        var normalized = DisplayNames.Normalize(displayName);
        if (normalized is not null)
        {
            if (normalized.Length > DisplayNames.MaxLength)
            {
                return DomainErrors.PlayerProfile.DisplayNameTooLong(normalized.Length);
            }

            if (!DisplayNames.HasAllowedCharacters(normalized))
            {
                return DomainErrors.PlayerProfile.DisplayNameInvalid();
            }
        }

        DisplayName = normalized;
        return Result.Success();
    }

    /// <summary>Activates the account — its e-mail is confirmed; activating it again changes nothing.</summary>
    public void Activate()
    {
        IsActivated = true;
    }

    /// <summary>Points the profile at its avatar's current version (the images themselves live in the object storage).</summary>
    public void SetAvatar(string version)
    {
        AvatarVersion = version;
    }

    /// <summary>Whether a confirmation email was requested less than <paramref name="cooldown"/> before <paramref name="nowUtc"/>.</summary>
    public bool IsConfirmationEmailCoolingDown(TimeSpan cooldown, DateTime nowUtc) =>
        ConfirmationEmailRequestedAtUtc is { } last && nowUtc - last < cooldown;

    /// <summary>
    /// Requests an email confirmation message for this player — refused within the cooldown. Raises a domain
    /// event that is dispatched via the transactional outbox and handled asynchronously, so registration never
    /// blocks on email delivery; the request time is the state change it is saved with.
    /// </summary>
    public Result RequestEmailConfirmation(string email, string token, string? returnUrl, TimeSpan cooldown, DateTime nowUtc)
    {
        if (IsConfirmationEmailCoolingDown(cooldown, nowUtc))
        {
            return DomainErrors.PlayerProfile.ConfirmationEmailCoolingDown(Id);
        }

        ConfirmationEmailRequestedAtUtc = nowUtc;
        AddDomainEvent(new EmailConfirmationRequestedDomainEvent(Id, email, token, returnUrl));
        return Result.Success();
    }

    /// <summary>
    /// Requests a password reset email for this account — refused within the cooldown, so the links already sent keep
    /// working and the mailbox is not flooded. Raises <see cref="PasswordResetRequestedDomainEvent"/>, delivered through
    /// the outbox; the request time is the state change it is saved with.
    /// </summary>
    public Result RequestPasswordReset(string email, string token, string? returnUrl, TimeSpan cooldown, DateTime nowUtc)
    {
        if (PasswordResetEmailRequestedAtUtc is { } last && nowUtc - last < cooldown)
        {
            return DomainErrors.PlayerProfile.PasswordResetEmailCoolingDown(Id);
        }

        PasswordResetEmailRequestedAtUtc = nowUtc;
        AddDomainEvent(new PasswordResetRequestedDomainEvent(Id, email, token, returnUrl));
        return Result.Success();
    }

    /// <summary>
    /// Records that the account's password was reset by an emailed link: the account is told so at
    /// <paramref name="email"/> (<see cref="PasswordResetDomainEvent"/>), and whatever it was signed in with elsewhere ends
    /// (<see cref="CredentialsChanged"/>).
    /// </summary>
    public void PasswordReset(string email)
    {
        AddDomainEvent(new PasswordResetDomainEvent(Id, email));
        CredentialsChanged();
    }

    /// <summary>
    /// Asks for the link that changes the account's e-mail address to <paramref name="newEmail"/>, sent to that address —
    /// refused within the cooldown. Raises <see cref="EmailChangeRequestedDomainEvent"/>, delivered through the outbox; the
    /// request time is the state change it is saved with.
    /// </summary>
    public Result RequestEmailChange(string newEmail, string token, TimeSpan cooldown, DateTime nowUtc)
    {
        var started = StartEmailChange(cooldown, nowUtc);
        if (started.IsSuccess)
        {
            AddDomainEvent(new EmailChangeRequestedDomainEvent(Id, newEmail, token));
        }

        return started;
    }

    /// <summary>
    /// Counts a change asked to an address another account holds as one asked: nothing is sent there, yet the cooldown
    /// starts as for any other address, so a taken address and a free one are answered alike — refused within the cooldown.
    /// </summary>
    public Result RequestEmailChangeToTakenAddress(TimeSpan cooldown, DateTime nowUtc) => StartEmailChange(cooldown, nowUtc);

    /// <summary>
    /// Records that the operator gave the account to the address <paramref name="email"/> (the account system keeps it,
    /// confirmed): the player is activated, a link setting a new password goes there — whatever the reset's cooldown, the
    /// operator asked — (<see cref="PasswordResetRequestedDomainEvent"/>), and whatever the account was signed in with ends
    /// (<see cref="CredentialsChanged"/>).
    /// </summary>
    public void Recovered(string email, string resetToken, DateTime nowUtc)
    {
        Activate();
        PasswordResetEmailRequestedAtUtc = nowUtc;
        AddDomainEvent(new PasswordResetRequestedDomainEvent(Id, email, resetToken, null));
        CredentialsChanged();
    }

    /// <summary>
    /// Records that someone tried to take the account's address — <paramref name="attempt"/>: the account is told so at
    /// <paramref name="email"/> (<see cref="AddressAttemptedDomainEvent"/>), at most once within the cooldown, whatever was
    /// tried — anyone who knows the address could try it again and again. Within it nothing is sent, and the one who tried
    /// learns nothing either way.
    /// </summary>
    public void AddressAttempted(AddressAttempt attempt, string email, TimeSpan cooldown, DateTime nowUtc)
    {
        if (AddressAttemptEmailRequestedAtUtc is { } last && nowUtc - last < cooldown)
        {
            return;
        }

        AddressAttemptEmailRequestedAtUtc = nowUtc;
        AddDomainEvent(new AddressAttemptedDomainEvent(Id, email, attempt));
    }

    /// <summary>
    /// Records that the account's e-mail address changed from <paramref name="previousEmail"/> to
    /// <paramref name="newEmail"/>: the previous address is told so, the new one masked (<see cref="EmailChangedDomainEvent"/>),
    /// and whatever the account was signed in with elsewhere ends (<see cref="CredentialsChanged"/>).
    /// </summary>
    public void EmailChanged(string previousEmail, string newEmail, EmailChangeRevert revert, string revertToken)
    {
        AddDomainEvent(new EmailChangedDomainEvent(Id, previousEmail, EmailAddresses.Masked(newEmail), revert.Id, revertToken));
        CredentialsChanged();
    }

    /// <summary>
    /// Records that the account's previous address came back by the link of a change: whatever it was signed in with
    /// elsewhere ends (<see cref="CredentialsChanged"/>) — whoever made the change among them.
    /// </summary>
    public void EmailReverted() => CredentialsChanged();

    /// <summary>
    /// Asks to add a passkey: the request <paramref name="requestId"/> becomes the one a link may carry out, and the link
    /// goes to the account's address (<see cref="PasskeyAdditionRequestedDomainEvent"/>) — refused within the cooldown.
    /// </summary>
    public Result RequestPasskeyAddition(Guid requestId, string email, string token, TimeSpan cooldown, DateTime nowUtc)
    {
        var started = StartPasskeyChange(requestId, cooldown, nowUtc);
        if (started.IsSuccess)
        {
            AddDomainEvent(new PasskeyAdditionRequestedDomainEvent(Id, email, token));
        }

        return started;
    }

    /// <summary>
    /// Asks to remove the passkey <paramref name="passkeyId"/>: the request <paramref name="requestId"/> becomes the one a
    /// link may carry out, and the link goes to the account's address (<see cref="PasskeyRemovalRequestedDomainEvent"/>) —
    /// refused within the cooldown.
    /// </summary>
    public Result RequestPasskeyRemoval(Guid requestId, string email, string passkeyId, string token, TimeSpan cooldown, DateTime nowUtc)
    {
        var started = StartPasskeyChange(requestId, cooldown, nowUtc);
        if (started.IsSuccess)
        {
            AddDomainEvent(new PasskeyRemovalRequestedDomainEvent(Id, email, passkeyId, token));
        }

        return started;
    }

    /// <summary>Records that the asked passkey was added: the request is carried out, its link works no more.</summary>
    public void PasskeyAdded() => PasskeyChangeRequestId = null;

    /// <summary>
    /// Records that the asked passkey was removed: the request is carried out, and whatever the account was signed in with
    /// elsewhere ends (<see cref="CredentialsChanged"/>) — the key may have been someone else's.
    /// </summary>
    public void PasskeyRemoved()
    {
        PasskeyChangeRequestId = null;
        CredentialsChanged();
    }

    private Result StartPasskeyChange(Guid requestId, TimeSpan cooldown, DateTime nowUtc)
    {
        if (PasskeyChangeRequestedAtUtc is { } last && nowUtc - last < cooldown)
        {
            return DomainErrors.Account.PasskeyChangeCoolingDown();
        }

        PasskeyChangeRequestedAtUtc = nowUtc;
        PasskeyChangeRequestId = requestId;
        return Result.Success();
    }

    private Result StartEmailChange(TimeSpan cooldown, DateTime nowUtc)
    {
        if (EmailChangeEmailRequestedAtUtc is { } last && nowUtc - last < cooldown)
        {
            return DomainErrors.Account.EmailChangeCoolingDown(cooldown);
        }

        EmailChangeEmailRequestedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Brings the admin badge — whether the account holds the admin's rights — in line with its role; returns whether it
    /// changed. Rights that go raise <see cref="AdminRightsRevokedDomainEvent"/>.
    /// </summary>
    public bool SetAdmin(bool isAdmin)
    {
        if (IsAdmin == isAdmin)
        {
            return false;
        }

        IsAdmin = isAdmin;
        if (!isAdmin)
        {
            AddDomainEvent(new AdminRightsRevokedDomainEvent(Id));
        }

        return true;
    }

    public Result Ban(Guid bannedByAdminId, string reason, DateTime nowUtc)
    {
        if (IsBanned)
        {
            return DomainErrors.PlayerProfile.AlreadyBanned(Id);
        }

        IsBanned = true;
        BanReason = reason;
        BannedByAdminId = bannedByAdminId;
        BannedAtUtc = nowUtc;
        UnbannedAtUtc = null;

        AddDomainEvent(new PlayerBannedDomainEvent(Id, reason, bannedByAdminId));
        return Result.Success();
    }

    public Result Unban(DateTime nowUtc)
    {
        if (!IsBanned)
        {
            return DomainErrors.PlayerProfile.NotBanned(Id);
        }

        IsBanned = false;
        UnbannedAtUtc = nowUtc;
        return Result.Success();
    }

    /// <summary>
    /// Records that what the account signs in with changed — the account system keeps it: raises
    /// <see cref="AccountCredentialsChangedDomainEvent"/>, on which whatever the account was signed in with elsewhere ends.
    /// </summary>
    public void CredentialsChanged() => AddDomainEvent(new AccountCredentialsChangedDomainEvent(Id));

    /// <summary>
    /// Deactivates (soft-deletes) the account: the login gate then rejects sign-in, and
    /// <see cref="AccountDeactivatedDomainEvent"/> ends whatever it is signed in with.
    /// </summary>
    public Result Deactivate(DateTime nowUtc)
    {
        if (IsDeleted)
        {
            return DomainErrors.PlayerProfile.AlreadyDeactivated(Id);
        }

        IsDeleted = true;
        DeletedAtUtc = nowUtc;
        AddDomainEvent(new AccountDeactivatedDomainEvent(Id));
        return Result.Success();
    }

    /// <summary>Reactivates a deactivated account (admin action, mirrors Unban).</summary>
    public Result Reactivate()
    {
        if (!IsDeleted)
        {
            return DomainErrors.PlayerProfile.NotDeactivated(Id);
        }

        IsDeleted = false;
        DeletedAtUtc = null;
        return Result.Success();
    }
}
