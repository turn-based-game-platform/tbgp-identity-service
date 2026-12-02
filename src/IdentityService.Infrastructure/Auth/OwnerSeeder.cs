using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Logging;
using TurnBasedGame.IdentityService.Infrastructure.Services;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Seeds the account roles and the platform's one owner. The roles always exist, so the owner can grant
/// the admin role. The owner is created from <see cref="OwnerOptions"/> only while no account holds the owner role — a
/// confirmed account with the role and a profile, without an email — and never changed afterwards: its password is a
/// first one, which the owner changes, and the section can then leave the configuration. Without an owner and without
/// the section, a start that requires an owner (production) stops. An address that belongs to an account already stops
/// the start too: an account someone registered is never promoted. Invoked from Program.cs after the migrations (not a
/// hosted service, to avoid racing schema creation), in one transaction under a lock of its own, so instances starting
/// together seed one at a time.
/// </summary>
public static class OwnerSeeder
{
    /// <summary>The key of the seed's transaction lock.</summary>
    private const string SeedLock = "identity:seed:owner";

    public static async Task SeedAsync(
        IServiceProvider services, OwnerOptions owner, bool ownerRequired, ILogger logger, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();

        // Instances starting together seed one at a time: the next waits for this one to commit, then finds the roles and
        // the owner there. The role and account stores save on their own, through this scope's context — inside the
        // transaction, so a failure leaves no account behind to block the address either.
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.LockForTransactionAsync(SeedLock, ct);

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { AccountRoles.Admin, AccountRoles.Owner })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                Ensure(await roles.CreateAsync(new IdentityRole<Guid>(role)), $"create the role {role}");
                IdentityLog.RoleSeeded(logger, role);
            }
        }

        var seeded = await SeedOwnerAsync(scope.ServiceProvider, db, owner, ownerRequired, logger, ct);
        await transaction.CommitAsync(ct);
        if (seeded is { } ownerId)
        {
            IdentityLog.OwnerSeeded(logger, ownerId);
        }
    }

    /// <summary>The owner, made while no account holds the owner role; the new owner's id, or null when none is made.</summary>
    private static async Task<Guid?> SeedOwnerAsync(
        IServiceProvider services, IdentityDbContext db, OwnerOptions owner, bool ownerRequired, ILogger logger, CancellationToken ct)
    {
        var users = services.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var owners = await users.GetUsersInRoleAsync(AccountRoles.Owner);
        if (owners.Count > 0)
        {
            if (owner.IsConfigured && !owners.Any(o => string.Equals(o.Email, owner.Email, StringComparison.OrdinalIgnoreCase)))
            {
                IdentityLog.OwnerAlreadyThere(logger);
            }

            return null;
        }

        if (!owner.IsConfigured)
        {
            if (ownerRequired)
            {
                throw new InvalidOperationException(
                    $"The platform has no owner and the '{OwnerOptions.SectionName}' configuration section names none: it is required here.");
            }

            IdentityLog.NoOwnerConfigured(logger);
            return null;
        }

        if (string.IsNullOrWhiteSpace(owner.Email) || string.IsNullOrWhiteSpace(owner.Password) || string.IsNullOrWhiteSpace(owner.Nickname))
        {
            throw new InvalidOperationException(
                $"The '{OwnerOptions.SectionName}' section names the owner only in part: {nameof(OwnerOptions.Email)}, " +
                $"{nameof(OwnerOptions.Password)} and {nameof(OwnerOptions.Nickname)} are all required.");
        }

        var problem = !Passwords.IsValid(owner.Password) ? $"{Passwords.MinLength} to {Passwords.MaxLength} characters."
            : Passwords.IsObvious(owner.Password) ? DomainErrors.Account.PasswordObviousMessage
            : Passwords.HoldsTheAccountsName(owner.Password, owner.Email, owner.Nickname) ? DomainErrors.Account.PasswordHoldsNameMessage
            : null;
        if (problem is not null)
        {
            throw new InvalidOperationException(
                $"'{OwnerOptions.SectionName}:{nameof(OwnerOptions.Password)}' is not a valid password: {problem}");
        }

        if (!Nicknames.IsValid(owner.Nickname))
        {
            throw new InvalidOperationException(
                $"'{OwnerOptions.SectionName}:{nameof(OwnerOptions.Nickname)}' is not a valid nickname: " +
                $"{Nicknames.MinLength} to {Nicknames.MaxLength} Latin letters, digits, '_', '-' and '.'.");
        }

        if (await users.FindByEmailAsync(owner.Email) is not null)
        {
            throw new InvalidOperationException(
                "The owner's address belongs to an existing account, and an account is never promoted to owner.");
        }

        var normalizedNickname = Nicknames.Normalize(owner.Nickname);
        if (await db.PlayerProfiles.IgnoreQueryFilters().AnyAsync(p => p.NormalizedNickname == normalizedNickname, ct))
        {
            throw new InvalidOperationException(
                $"'{OwnerOptions.SectionName}:{nameof(OwnerOptions.Nickname)}' is the nickname of an existing account.");
        }

        var user = AccountService.NewAccount(owner.Email);
        user.EmailConfirmed = true;
        Ensure(await users.CreateAsync(user, owner.Password), "create the owner's account");
        Ensure(await users.AddToRoleAsync(user, AccountRoles.Owner), "give the owner the owner role");

        var profile = PlayerProfile.Create(user.Id, owner.Nickname, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        profile.Activate();
        profile.SetAdmin(true);
        db.PlayerProfiles.Add(profile);
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    private static void Ensure(IdentityResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {what}: {string.Join(' ', result.Errors.Select(e => e.Description))}");
        }
    }
}
