using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

/// <summary>
/// The players, each under its account's id. A read either hides the deactivated (the soft-delete filter) or names that
/// it does not; a player read starts from the public profiles.
/// </summary>
public interface IPlayerProfileRepository
{
    /// <summary>Tracked, for a command — a deactivated profile is hidden.</summary>
    Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tracked, deactivated included — for a command that changes an account whatever its state.</summary>
    Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Read-only, deactivated included — for the sign-in gate, which refuses a deactivated or banned account: the profile
    /// is not tracked, so a change to it — and an event it raises — is never saved.
    /// </summary>
    Task<PlayerProfile?> GetForSignInAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(PlayerProfile profile, CancellationToken ct = default);

    /// <summary>
    /// Whether another account — deactivated ones included — holds <paramref name="nickname"/> in any case
    /// (<see cref="Nicknames.Normalize"/>); the profile <paramref name="exceptId"/> names is not counted.
    /// </summary>
    Task<bool> IsNicknameTakenAsync(string nickname, Guid? exceptId = null, CancellationToken ct = default);

    /// <summary>
    /// Holds <paramref name="nickname"/>, in any case, until the transaction ends: another command taking it waits for the
    /// commit, then finds it taken — the unique index stays the guarantee, the hold turns the race it settles into the
    /// answer of a taken nickname. Take it before <see cref="IsNicknameTakenAsync"/>; needs an open transaction (a command's).
    /// </summary>
    Task HoldNicknameAsync(string nickname, CancellationToken ct = default);

    /// <summary>
    /// Holds the avatar of player <paramref name="playerId"/> until the transaction ends: another upload of theirs waits for
    /// the commit, then reads the version this one kept and removes it — so two uploads at once leave no images behind and
    /// neither loses its write. Take it before the profile is read; needs an open transaction (a command's).
    /// </summary>
    Task HoldAvatarAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>
    /// Holds what account <paramref name="accountId"/> signs in with — its password, address and passkeys — until the
    /// transaction ends: an emailed link changing them posted twice at once runs once, the second waiting for the commit
    /// and finding the link spent. Take it before the profile is read; needs an open transaction (a command's).
    /// </summary>
    Task HoldCredentialsAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>
    /// Removes the players whose account never confirmed its address and registered before
    /// <paramref name="registeredBeforeUtc"/>, with their accounts — the one deletion of an account there is; one confirmed
    /// while it runs stays. Answers how many went.
    /// </summary>
    Task<int> RemoveUnconfirmedAsync(DateTime registeredBeforeUtc, CancellationToken ct = default);

    // The reads players make: for players an account whose e-mail is not confirmed does not exist — it never signed in,
    // and anyone can make one under any name. A command loads by id with GetByIdAsync, an unconfirmed account included; one
    // that acts on a deactivated account, with GetByIdIncludingDeactivatedAsync.

    /// <summary>
    /// A profile as players see it, untracked: <c>null</c> for an unknown id and for an account whose e-mail is not
    /// confirmed alike.
    /// </summary>
    Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// The profiles of a set of ids (bounded by the caller) as players see them — accounts whose e-mail is not confirmed
    /// left out.
    /// </summary>
    Task<List<PlayerProfile>> GetPublicByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>
    /// A page of the accounts' registry — deactivated ones included: those whose nickname, display name or e-mail
    /// contains <paramref name="search"/>, in <paramref name="status"/>, in the order the page names
    /// (<see cref="PlayerLists.AdminSorts"/>).
    /// </summary>
    Task<OffsetPage<AccountEntry>> GetAccountRegistryAsync(
        OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default);

    /// <summary>
    /// A page of the player picker — a feed of players to find and invite (banned and deactivated excluded): those
    /// whose nickname or display name contains <paramref name="search"/>, by nickname (<see cref="PlayerLists.PickerSorts"/>).
    /// </summary>
    Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default);
}
