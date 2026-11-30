using System.Buffers.Text;
using Microsoft.AspNetCore.Identity;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// ASP.NET Core Identity's passkeys behind <see cref="IAccountPasskeys"/>: the ceremony of a new key on
/// <see cref="SignInManager{TUser}"/> (its challenge in this browser's cookie), the keys in the account store.
/// </summary>
public sealed class AccountPasskeys(
    UserManager<IdentityUser<Guid>> userManager,
    SignInManager<IdentityUser<Guid>> signIns) : IAccountPasskeys
{
    public async Task<IReadOnlyList<AccountPasskey>> ListAsync(Guid userId, CancellationToken ct = default) =>
        [.. (await userManager.GetPasskeysAsync(await FindAccountAsync(userId)))
            .OrderBy(passkey => passkey.CreatedAt)
            .Select(Of)];

    public async Task<AccountPasskey?> FindAsync(Guid userId, string passkeyId, CancellationToken ct = default) =>
        CredentialId(passkeyId) is { } credentialId
        && await userManager.GetPasskeyAsync(await FindAccountAsync(userId), credentialId) is { } passkey
            ? Of(passkey)
            : null;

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

    private static AccountPasskey Of(UserPasskeyInfo passkey) =>
        new(Base64Url.EncodeToString(passkey.CredentialId), passkey.Name ?? string.Empty, passkey.CreatedAt);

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
