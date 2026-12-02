using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RevertEmailChange;

/// <summary>
/// The way back in one transaction: the previous address the account's again, confirmed, with the new password under a new
/// stamp (every sign-in here ends), the keys added since the change removed, every token revoked, the event on which the
/// apps end the sessions and the hub the connections; this way back spent, and those of the later changes with it. A link
/// that does not open, an account gone or an address another account took since: one answer, nothing changed.
/// </summary>
public sealed class RevertEmailChangeCommandHandler(
    IEmailChangeRevertRepository reverts,
    IPlayerProfileRepository profiles,
    IAccountService accounts,
    TimeProvider clock,
    ILogger<RevertEmailChangeCommandHandler> logger)
    : IRequestHandler<RevertEmailChangeCommand, Result>
{
    public async Task<Result> Handle(RevertEmailChangeCommand cmd, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var revert = await reverts.GetByIdAsync(cmd.RevertId, ct);

        // Two posts of the same link at once both pass here; the second then waits on the account's row the first
        // updates, and Identity's concurrency stamp refuses it once the first commits — the way back works once.
        if (revert is null || !revert.Opens(cmd.Token, nowUtc))
        {
            return DomainErrors.Account.InvalidEmailChangeLink();
        }

        var profile = await profiles.GetByIdAsync(revert.AccountId, ct);
        if (profile is null
            || (await accounts.FindAccountAsync(revert.PreviousEmail, ct) is { } holder && holder.UserId != revert.AccountId))
        {
            return DomainErrors.Account.InvalidEmailChangeLink();
        }

        if (Passwords.HoldsTheAccountsName(cmd.NewPassword, revert.PreviousEmail, profile.Nickname))
        {
            return DomainErrors.Account.PasswordHoldsName();
        }

        var reverted = await accounts.RevertEmailAsync(revert.AccountId, revert.PreviousEmail, cmd.NewPassword, revert.KeptPasskeyIds, ct);
        if (reverted.IsFailure)
        {
            return reverted;
        }

        await accounts.RevokeTokensAsync(revert.AccountId, ct);
        revert.Use(nowUtc);
        foreach (var later in await reverts.GetLaterAsync(revert.AccountId, revert.ChangedAtUtc, ct))
        {
            later.Use(nowUtc);
        }

        profile.EmailReverted();
        AccountLog.EmailReverted(logger, revert.AccountId);
        return Result.Success();
    }
}
