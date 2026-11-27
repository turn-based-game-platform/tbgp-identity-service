using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Entities;

public sealed class PlayerProfile : AggregateRoot<Guid>, IAuditable, ISoftDeletable
{
    /// <summary>The longest ban reason an admin may give — the validator's limit and the column's.</summary>
    public const int MaxBanReasonLength = 500;

    public Guid UserId { get; private set; }
    public string DisplayName { get; private set; } = null!;

    /// <summary>The display name as it is unique and ordered — whatever its case (<see cref="DisplayNames.Normalize"/>).</summary>
    public string NormalizedDisplayName { get; private set; } = null!;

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

    private PlayerProfile(Guid id, Guid userId, string displayName, DateTime registeredAtUtc) : base(id)
    {
        UserId = userId;
        DisplayName = displayName;
        NormalizedDisplayName = DisplayNames.Normalize(displayName);
        RegisteredAtUtc = registeredAtUtc;
    }

    /// <summary>A new account's profile — not activated until its e-mail is confirmed.</summary>
    public static PlayerProfile Create(Guid userId, string displayName, DateTime registeredAtUtc)
    {
        return new PlayerProfile(GuidV7.NewGuid(), userId, displayName, registeredAtUtc);
    }

    public Result SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return DomainErrors.PlayerProfile.DisplayNameEmpty();
        }

        if (displayName.Length < DisplayNames.MinLength)
        {
            return DomainErrors.PlayerProfile.DisplayNameTooShort(displayName.Length);
        }

        if (displayName.Length > DisplayNames.MaxLength)
        {
            return DomainErrors.PlayerProfile.DisplayNameTooLong(displayName.Length);
        }

        if (!DisplayNames.HasAllowedCharacters(displayName))
        {
            return DomainErrors.PlayerProfile.DisplayNameInvalid();
        }

        DisplayName = displayName;
        NormalizedDisplayName = DisplayNames.Normalize(displayName);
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
        AddDomainEvent(new EmailConfirmationRequestedDomainEvent(UserId, email, token, returnUrl));
        return Result.Success();
    }

    /// <summary>Brings the admin badge in line with the account's role; returns whether it changed.</summary>
    public bool SetAdmin(bool isAdmin)
    {
        if (IsAdmin == isAdmin)
        {
            return false;
        }

        IsAdmin = isAdmin;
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

    /// <summary>Deactivates (soft-deletes) the account. The login gate then rejects sign-in.</summary>
    public Result Deactivate(DateTime nowUtc)
    {
        if (IsDeleted)
        {
            return DomainErrors.PlayerProfile.AlreadyDeactivated(Id);
        }

        IsDeleted = true;
        DeletedAtUtc = nowUtc;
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
