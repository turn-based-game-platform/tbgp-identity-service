using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Domain.Entities;

public sealed class PlayerProfile : AggregateRoot<Guid>, IAuditable
{
    public Guid UserId { get; private set; }
    public string DisplayName { get; private set; } = null!;
    public string? AvatarObjectKey { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }

    public bool IsBanned { get; private set; }
    public string? BanReason { get; private set; }
    public Guid? BannedByAdminId { get; private set; }
    public DateTime? BannedAtUtc { get; private set; }
    public DateTime? UnbannedAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }

    private PlayerProfile() { }

    private PlayerProfile(Guid id, Guid userId, string displayName) : base(id)
    {
        UserId = userId;
        DisplayName = displayName;
        RegisteredAtUtc = DateTime.UtcNow;
    }

    public static PlayerProfile Create(Guid userId, string displayName)
    {
        return new PlayerProfile(GuidV7.NewGuid(), userId, displayName);
    }

    public Result SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return DomainErrors.PlayerProfile.DisplayNameEmpty();
        }

        if (displayName.Length > 50)
        {
            return DomainErrors.PlayerProfile.DisplayNameTooLong(displayName.Length);
        }

        DisplayName = displayName;
        return Result.Success();
    }

    public void SetAvatar(string objectKey)
    {
        AvatarObjectKey = objectKey;
    }

    /// <summary>
    /// Requests an email confirmation message for this player. Raises a domain event
    /// that is dispatched via the transactional outbox and handled asynchronously, so
    /// registration never blocks on email delivery.
    /// </summary>
    public void RequestEmailConfirmation(Guid userId, string email, string token)
    {
        AddDomainEvent(new EmailConfirmationRequestedDomainEvent(userId, email, token));
    }

    public Result Ban(Guid bannedByAdminId, string reason)
    {
        if (IsBanned)
        {
            return DomainErrors.PlayerProfile.AlreadyBanned(Id);
        }

        IsBanned = true;
        BanReason = reason;
        BannedByAdminId = bannedByAdminId;
        BannedAtUtc = DateTime.UtcNow;
        UnbannedAtUtc = null;

        AddDomainEvent(new PlayerBannedDomainEvent(Id, reason, bannedByAdminId));
        return Result.Success();
    }

    public Result Unban()
    {
        if (!IsBanned)
        {
            return DomainErrors.PlayerProfile.NotBanned(Id);
        }

        IsBanned = false;
        UnbannedAtUtc = DateTime.UtcNow;
        return Result.Success();
    }
}
