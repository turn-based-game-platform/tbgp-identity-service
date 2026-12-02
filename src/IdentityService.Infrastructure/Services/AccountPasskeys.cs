using System.Buffers.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// ASP.NET Core Identity's passkeys behind <see cref="IAccountPasskeys"/>: the ceremony of a new key on
/// <see cref="SignInManager{TUser}"/> (its challenge in this browser's cookie), the keys in the account store.
/// </summary>
public sealed class AccountPasskeys(
    UserManager<IdentityUser<Guid>> userManager,
    SignInManager<IdentityUser<Guid>> signIns,
    IPlayerProfileRepository profiles,
    IdentityDbContext db,
    TimeProvider clock) : IAccountPasskeys
{
    public async Task<IReadOnlyList<AccountPasskey>> ListAsync(Guid userId, CancellationToken ct = default)
    {
        var passkeys = await userManager.GetPasskeysAsync(await FindAccountAsync(userId));
        var ids = passkeys.Select(passkey => passkey.CredentialId).ToList();
        var lastSignIns = await db.PasskeySignIns.Where(signIn => ids.Contains(signIn.CredentialId))
            .ToDictionaryAsync(signIn => Base64Url.EncodeToString(signIn.CredentialId), signIn => signIn.LastAtUtc, ct);
        return [.. passkeys.OrderBy(passkey => passkey.CreatedAt).Select(passkey => Of(passkey, lastSignIns))];
    }

    public async Task<AccountPasskey?> FindAsync(Guid userId, string passkeyId, CancellationToken ct = default) =>
        CredentialId(passkeyId) is { } credentialId
        && await userManager.GetPasskeyAsync(await FindAccountAsync(userId), credentialId) is { } passkey
            ? Of(passkey, new Dictionary<string, DateTime>())
            : null;

    public async Task<string> MakeRequestOptionsAsync(CancellationToken ct = default) =>
        await signIns.MakePasskeyRequestOptionsAsync(user: null);

    public async Task<Result<Guid>> SignInAsync(string credentialJson, CancellationToken ct = default)
    {
        // The ceremony's own checks: this browser's challenge, the origin, the person verified, the signature by the key
        // the account keeps, its sign count growing (a copied key is refused).
        var assertion = await signIns.PerformPasskeyAssertionAsync(credentialJson);
        if (!assertion.Succeeded)
        {
            return DomainErrors.Account.PasskeySignInFailed();
        }

        // The sign-in's gate, as for a password — but the password's lockout, which a key cannot be guessing.
        var account = assertion.User;
        var profile = await profiles.GetForSignInAsync(account.Id, ct);
        if (profile is { IsBanned: true })
        {
            return DomainErrors.Account.Banned();
        }

        if (profile is { IsDeleted: true })
        {
            return DomainErrors.Account.Deactivated();
        }

        if (!account.EmailConfirmed)
        {
            return DomainErrors.Account.EmailNotConfirmed();
        }

        Ensure(await userManager.AddOrUpdatePasskeyAsync(account, assertion.Passkey), "keep the passkey's sign count");
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await db.PasskeySignIns.FindAsync([assertion.Passkey.CredentialId], ct) is { } lastSignIn)
        {
            lastSignIn.LastAtUtc = nowUtc;
        }
        else
        {
            db.PasskeySignIns.Add(new PasskeySignIn { CredentialId = assertion.Passkey.CredentialId, LastAtUtc = nowUtc });
        }

        await db.SaveChangesAsync(ct);
        return account.Id;
    }

    public async Task<bool> ChangeTakesAPasskeyAsync(Guid userId, CancellationToken ct = default)
    {
        var account = await FindAccountAsync(userId);
        return AccountRoles.RoleOf(await userManager.GetRolesAsync(account)).HoldsAdminRights()
            && (await userManager.GetPasskeysAsync(account)).Count > 0;
    }

    public async Task<string> GenerateChangeTokenAsync(Guid userId, string purpose, CancellationToken ct = default) =>
        await userManager.GenerateUserTokenAsync(await FindAccountAsync(userId), TokenOptions.DefaultProvider, purpose);

    public async Task<bool> IsChangeTokenValidAsync(Guid userId, string purpose, string token, CancellationToken ct = default) =>
        await userManager.VerifyUserTokenAsync(await FindAccountAsync(userId), TokenOptions.DefaultProvider, purpose, token);

    public async Task<string> MakeCreationOptionsAsync(Guid userId, CancellationToken ct = default)
    {
        // The browser shows the key under the address the account signs in with.
        var email = (await FindAccountAsync(userId)).Email!;
        return await signIns.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity { Id = userId.ToString(), Name = email, DisplayName = email });
    }

    public async Task<Result> AddAsync(Guid userId, string credentialJson, string name, CancellationToken ct = default)
    {
        // The ceremony's own checks: this browser's challenge, the origin, the person verified, a key no account holds.
        var attestation = await signIns.PerformPasskeyAttestationAsync(credentialJson);
        if (!attestation.Succeeded || attestation.UserEntity.Id != userId.ToString())
        {
            return DomainErrors.Account.PasskeyNotCreated();
        }

        attestation.Passkey.Name = name;
        var added = await userManager.AddOrUpdatePasskeyAsync(await FindAccountAsync(userId), attestation.Passkey);
        return added.Succeeded
            ? Result.Success()
            : Result.Failure(added.Errors.Select(e => DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
    }

    public async Task RemoveAsync(Guid userId, string passkeyId, CancellationToken ct = default)
    {
        var account = await FindAccountAsync(userId);
        Ensure(await userManager.RemovePasskeyAsync(account, CredentialId(passkeyId)!), "remove a passkey");

        // Identity leaves the stamp as it was; a key gone ends the sign-ins it may have made.
        Ensure(await userManager.UpdateSecurityStampAsync(account), "renew the security stamp");
    }

    private static AccountPasskey Of(UserPasskeyInfo passkey, IReadOnlyDictionary<string, DateTime> lastSignIns)
    {
        var id = Base64Url.EncodeToString(passkey.CredentialId);
        return new(id, passkey.Name ?? string.Empty, passkey.CreatedAt, lastSignIns.TryGetValue(id, out var at) ? at : null);
    }

    /// <summary>The credential id a key's base64url names, or null for what is not base64url.</summary>
    private static byte[]? CredentialId(string passkeyId)
    {
        try
        {
            return Base64Url.DecodeFromChars(passkeyId);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Ensure(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Could not {what}: {string.Join(' ', result.Errors.Select(e => e.Description))}");
        }
    }

    // A profile always has its account; a missing one is a broken invariant, not a client's mistake.
    private async Task<IdentityUser<Guid>> FindAccountAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
        ?? throw new InvalidOperationException($"The account {userId} of a player profile does not exist.");
}
