using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenIddict.Abstractions;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

public sealed class AccountService(
    UserManager<IdentityUser<Guid>> userManager,
    IdentityDbContext db,
    IPasswordLockoutRepository lockouts,
    IOpenIddictTokenManager tokens,
    SignInGate gate,
    IOptions<AuthOptions> auth,
    TimeProvider clock,
    ILogger<AccountService> logger) : IAccountService
{
    private static readonly IdentityUser<Guid> DummyUser = new();
    private static string? _dummyHash;

    /// <summary>
    /// A hash of a random password, made by this service's own hasher (same algorithm and cost), once per process. Its
    /// field is set without a lock: two first calls at once each make a hash, and either serves.
    /// </summary>
    private string DummyHash() =>
        _dummyHash ??= userManager.PasswordHasher.HashPassword(DummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public async Task<Result<Registration>> RegisterAsync(string email, string password, CancellationToken ct = default)
    {
        var user = NewAccount(email);

        // Identity checks and hashes the password before it checks the address, so a taken address costs what a free one does.
        var result = await CreateAsync(user, password);
        if (result.Succeeded)
        {
            return Result<Registration>.Success(new AccountCreated(user.Id));
        }

        if (result.Errors.Any(e => e.Code == userManager.ErrorDescriber.DuplicateEmail(email).Code))
        {
            // An account removed since the check (never confirmed, past its lifetime) left the address free: register it.
            return await FindAccountAsync(email, ct) is { } holder
                ? Result<Registration>.Success(new AddressHeld(holder))
                : await RegisterAsync(email, password, ct);
        }

        // Remaining ASP.NET Identity failures (weak password, invalid email, etc.) are input validation.
        return Result<Registration>.Failure(result.Errors.Select(e =>
            DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
    }

    /// <summary>
    /// Identity's creation of an account, a race for its address lost at the write answered as Identity answers an address
    /// it found taken.
    /// </summary>
    private async Task<IdentityResult> CreateAsync(IdentityUser<Guid> user, string password)
    {
        try
        {
            return await userManager.CreateAsync(user, password);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IdentityDbContext.EmailIndex
        })
        {
            // Another account took the address between Identity's check and this write. The save went back to the
            // savepoint EF Core sets in a running transaction, so the command goes on — without this account, let go.
            db.Entry(user).State = EntityState.Detached;
            return IdentityResult.Failed(userManager.ErrorDescriber.DuplicateEmail(user.Email!));
        }
    }

    public async Task<Result<string>> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return DomainErrors.Account.InvalidCredentials();
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        return Result<string>.Success(token);
    }

    public async Task<Result<string>> RenewEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return DomainErrors.Account.InvalidCredentials();
        }

        // A token is bound to the security stamp it was issued under: a new stamp invalidates every link sent before.
        var rotated = await userManager.UpdateSecurityStampAsync(user);
        if (!rotated.Succeeded)
        {
            return Result<string>.Failure(rotated.Errors.Select(e =>
                DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        return Result<string>.Success(token);
    }

    public async Task<UnconfirmedAccount?> FindUnconfirmedAccountAsync(string email, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is { EmailConfirmed: false, Email: { } registered }
            ? new UnconfirmedAccount(user.Id, registered)
            : null;
    }

    public async Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return DomainErrors.Account.InvalidCredentials();
        }

        if (user.EmailConfirmed)
        {
            return Result.Success();
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? Result.Success()
            : Result.Failure(DomainErrors.Account.InvalidConfirmationToken());
    }

    public async Task<Result<Guid>> ValidateLoginAsync(string email, string password, string network, CancellationToken ct = default)
    {
        // Every answer up to the password check costs one password hash and reads the same — an unknown address, a wrong
        // password and a locked pair alike; a wrong password's count adds only a short write. An account is found by its
        // address, unique among the accounts; its name is its id.
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            userManager.PasswordHasher.VerifyHashedPassword(DummyUser, DummyHash(), password);
            IdentityLog.SignInNamedNoAccount(logger);
            return DomainErrors.Account.InvalidCredentials();
        }

        if (!await PasswordOpensAsync(user, password, network, ct))
        {
            return DomainErrors.Account.InvalidCredentials();
        }

        return await gate.RefusalAsync(user, ct) is { } refusal
            ? refusal
            : Result<Guid>.Success(user.Id);
    }

    public async Task<RegisteredAccount?> FindAccountAsync(string email, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is { Email: { } registered }
            ? new RegisteredAccount(user.Id, registered)
            : null;
    }

    public async Task<string> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken ct = default) =>
        await userManager.GeneratePasswordResetTokenAsync(await FindAccountAsync(userId));

    public async Task<bool> IsPasswordResetTokenValidAsync(Guid userId, string token, CancellationToken ct = default) =>
        await userManager.FindByIdAsync(userId.ToString()) is { } user
        && await userManager.VerifyUserTokenAsync(
            user, userManager.Options.Tokens.PasswordResetTokenProvider, UserManager<IdentityUser<Guid>>.ResetPasswordTokenPurpose, token);

    public async Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default)
    {
        // The token first: before it holds, nothing about the account is said — not even whether a password is its own.
        if (!await IsPasswordResetTokenValidAsync(userId, token, ct))
        {
            return DomainErrors.Account.InvalidResetLink();
        }

        var user = await FindAccountAsync(userId);
        if (await userManager.CheckPasswordAsync(user, newPassword))
        {
            return DomainErrors.Account.PasswordUnchanged();
        }

        // Identity checks the token again, then keeps the new password under a new security stamp.
        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (result.Errors.Any(e => e.Code == userManager.ErrorDescriber.InvalidToken().Code))
        {
            return DomainErrors.Account.InvalidResetLink();
        }

        if (!result.Succeeded)
        {
            return Result.Failure(result.Errors.Select(e => DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
        }

        await lockouts.LiftAllAsync(user.Id, ct);

        // The link proved the mailbox: an address never confirmed is confirmed now, through Identity's own path — whoever
        // registered it first, without the mailbox, no longer knows the password either.
        if (!user.EmailConfirmed)
        {
            await userManager.ConfirmEmailAsync(user, await userManager.GenerateEmailConfirmationTokenAsync(user));
        }

        return Result.Success();
    }

    public async Task<string> GetEmailAsync(Guid userId, CancellationToken ct = default) =>
        (await FindAccountAsync(userId)).Email
        ?? throw new InvalidOperationException($"The account {userId} of a player profile has no e-mail address.");

    public async Task<Result> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, string network, CancellationToken ct = default)
    {
        var user = await FindAccountAsync(userId);
        if (!await PasswordOpensAsync(user, currentPassword, network, ct))
        {
            return DomainErrors.Account.CurrentPasswordWrong();
        }

        // Identity checks the current password again — a password changed meanwhile is a mismatch — then keeps the new one
        // under a new security stamp.
        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (result.Errors.Any(e => e.Code == userManager.ErrorDescriber.PasswordMismatch().Code))
        {
            return DomainErrors.Account.CurrentPasswordWrong();
        }

        return result.Succeeded
            ? Result.Success()
            : Result.Failure(result.Errors.Select(e => DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
    }

    public async Task<Result> CheckPasswordAsync(Guid userId, string password, string network, CancellationToken ct = default) =>
        await PasswordOpensAsync(await FindAccountAsync(userId), password, network, ct)
            ? Result.Success()
            : DomainErrors.Account.CurrentPasswordWrong();

    public async Task<string> GenerateEmailChangeTokenAsync(Guid userId, string newEmail, CancellationToken ct = default) =>
        await userManager.GenerateChangeEmailTokenAsync(await FindAccountAsync(userId), newEmail);

    public async Task<bool> IsEmailChangeTokenValidAsync(Guid userId, string newEmail, string token, CancellationToken ct = default) =>
        await userManager.FindByIdAsync(userId.ToString()) is { } user
        && await userManager.VerifyUserTokenAsync(
            user, userManager.Options.Tokens.ChangeEmailTokenProvider, UserManager<IdentityUser<Guid>>.GetChangeEmailTokenPurpose(newEmail), token);

    public async Task<Result> ChangeEmailAsync(Guid userId, string newEmail, string token, CancellationToken ct = default)
    {
        // Identity checks the token, then keeps the address confirmed under a new security stamp; its uniqueness check
        // refuses an address another account took since the link was sent.
        var user = await FindAccountAsync(userId);
        var result = await userManager.ChangeEmailAsync(user, newEmail, token);
        if (result.Succeeded)
        {
            return Result.Success();
        }

        // Identity sets the address before it checks it, and the command saves whatever it tracks, a refusal too: the
        // account goes back to what the database holds.
        await db.Entry(user).ReloadAsync(ct);
        return result.Errors.Any(e => e.Code == userManager.ErrorDescriber.InvalidToken().Code || e.Code == userManager.ErrorDescriber.DuplicateEmail(newEmail).Code)
            ? DomainErrors.Account.InvalidEmailChangeLink()
            : Result.Failure(result.Errors.Select(e => DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
    }

    public async Task RecoverAsync(Guid userId, string newEmail, CancellationToken ct = default)
    {
        var user = await FindAccountAsync(userId);

        // Identity sets the address unconfirmed under a new stamp, then confirms it by its own token — the operator checked
        // the person, as the link checks a mailbox.
        Ensure(await userManager.SetEmailAsync(user, newEmail), "set the address");
        Ensure(await userManager.ConfirmEmailAsync(user, await userManager.GenerateEmailConfirmationTokenAsync(user)), "confirm the address");
        await lockouts.LiftAllAsync(user.Id, ct);

        // Whoever took the account may have added keys of their own: the person adds theirs anew.
        foreach (var passkey in await userManager.GetPasskeysAsync(user))
        {
            Ensure(await userManager.RemovePasskeyAsync(user, passkey.CredentialId), "remove a passkey");
        }

        Ensure(await userManager.UpdateSecurityStampAsync(user), "renew the security stamp");
    }

    public async Task<Result> RevertEmailAsync(
        Guid userId, string previousEmail, string newPassword, IReadOnlyCollection<string> keptPasskeyIds, CancellationToken ct = default)
    {
        var user = await FindAccountAsync(userId);

        // The password first, through Identity's own reset path and its validators: a refused one changes nothing.
        var password = await userManager.ResetPasswordAsync(user, await userManager.GeneratePasswordResetTokenAsync(user), newPassword);
        if (!password.Succeeded)
        {
            await db.Entry(user).ReloadAsync(ct);
            return Result.Failure(password.Errors.Select(e => DomainErrors.Account.IdentityFailure(e.Code, e.Description)).ToList());
        }

        Ensure(await userManager.SetEmailAsync(user, previousEmail), "set the address");
        Ensure(await userManager.ConfirmEmailAsync(user, await userManager.GenerateEmailConfirmationTokenAsync(user)), "confirm the address");
        await lockouts.LiftAllAsync(user.Id, ct);

        // The keys added since the change are whoever made it.
        foreach (var passkey in await userManager.GetPasskeysAsync(user))
        {
            if (!keptPasskeyIds.Contains(Base64Url.EncodeToString(passkey.CredentialId)))
            {
                Ensure(await userManager.RemovePasskeyAsync(user, passkey.CredentialId), "remove a passkey");
            }
        }

        Ensure(await userManager.UpdateSecurityStampAsync(user), "renew the security stamp");
        return Result.Success();
    }

    // In the command's transaction: the tokens and the account live in one database.
    public async Task RevokeTokensAsync(Guid userId, CancellationToken ct = default) =>
        await tokens.RevokeBySubjectAsync(userId.ToString(), ct);

    public async Task EndSignInsAsync(Guid userId, CancellationToken ct = default) =>
        Ensure(await userManager.UpdateSecurityStampAsync(await FindAccountAsync(userId)), "renew the security stamp");

    public async Task<AccountRole> GetRoleAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null ? AccountRole.Player : AccountRoles.RoleOf(await userManager.GetRolesAsync(user));
    }

    public async Task SetAdminAsync(Guid userId, bool isAdmin, CancellationToken ct = default)
    {
        var user = await FindAccountAsync(userId);
        if (await userManager.IsInRoleAsync(user, AccountRoles.Admin) == isAdmin)
        {
            return;
        }

        var result = isAdmin
            ? await userManager.AddToRoleAsync(user, AccountRoles.Admin)
            : await userManager.RemoveFromRoleAsync(user, AccountRoles.Admin);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not change the admin role of {userId}: {string.Join(' ', result.Errors.Select(e => e.Description))}");
        }
    }

    /// <summary>
    /// A new account, unconfirmed, under a new id: its name in the account system is that id — it never changes — so the
    /// address, which may change, is kept in one place, and the sign-in finds the account by it.
    /// </summary>
    public static IdentityUser<Guid> NewAccount(string email)
    {
        var id = GuidV7.NewGuid();
        return new IdentityUser<Guid> { Id = id, UserName = id.ToString(), Email = email, EmailConfirmed = false };
    }

    private static void Ensure(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {what} of an account: {string.Join(' ', result.Errors.Select(e => e.Code))}");
        }
    }

    /// <summary>
    /// Whether <paramref name="password"/>, given for the account from <paramref name="network"/>, opens it. A locked pair is
    /// answered as a wrong password, whatever was given — the hash is checked all the same, so the time tells nothing; a
    /// wrong one counts for the pair; the right one forgets the pair's wrong ones.
    /// </summary>
    private async Task<bool> PasswordOpensAsync(IdentityUser<Guid> user, string password, string network, CancellationToken ct)
    {
        var matches = await userManager.CheckPasswordAsync(user, password);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await lockouts.IsLockedAsync(user.Id, network, nowUtc, ct))
        {
            IdentityLog.PasswordWhileLocked(logger, user.Id);
            return false;
        }

        if (!matches)
        {
            IdentityLog.PasswordWrong(logger, user.Id);
            await CountFailureAsync(user.Id, network, nowUtc, ct);
            return false;
        }

        await lockouts.ForgiveAsync(user.Id, network, ct);
        return true;
    }

    /// <summary>
    /// Counts a wrong password for the pair, saved at once whatever the caller answers next: the pair's record is read held
    /// and written back in one transaction — the command's, or one of its own at the sign-in, which runs in none.
    /// </summary>
    private async Task CountFailureAsync(Guid accountId, string network, DateTime nowUtc, CancellationToken ct)
    {
        var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        await using (own)
        {
            var pair = await lockouts.GetForUpdateAsync(accountId, network, ct);
            if (pair is null)
            {
                pair = PasswordLockout.Start(accountId, network);
                await lockouts.AddAsync(pair, ct);
            }

            if (pair.Fail(nowUtc, auth.Value.Lockout.Rule))
            {
                IdentityLog.PairLocked(logger, accountId, pair.LockedUntilUtc!.Value);
            }

            await db.SaveChangesAsync(ct);
            if (own is not null)
            {
                await own.CommitAsync(ct);
            }
        }
    }

    // A profile always has its account; a missing one is a broken invariant, not a client's mistake.
    private async Task<IdentityUser<Guid>> FindAccountAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
        ?? throw new InvalidOperationException($"The account {userId} of a player profile does not exist.");
}
