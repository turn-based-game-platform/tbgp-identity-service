using MediatR;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.Register;

public sealed class RegisterCommandHandler(
    IAccountService accountService,
    IPlayerProfileRepository profileRepository,
    IOptions<AuthOptions> options,
    TimeProvider clock)
    : IRequestHandler<RegisterCommand, Result>
{
    public async Task<Result> Handle(RegisterCommand cmd, CancellationToken ct)
    {
        // A taken nickname is said before an account is made — a nickname is public. Held first, so a registration racing
        // for it waits for this one's commit and is told the same.
        await profileRepository.HoldNicknameAsync(cmd.Nickname, ct);
        if (await profileRepository.IsNicknameTakenAsync(cmd.Nickname, ct: ct))
        {
            return DomainErrors.PlayerProfile.NicknameTaken(cmd.Nickname);
        }

        var registration = await accountService.RegisterAsync(cmd.Email, cmd.Password, ct);
        if (registration.IsFailure)
        {
            return Result.Failure(registration.Errors);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        switch (registration.Value)
        {
            case AccountCreated created:
                await CreatePlayerAsync(cmd, created.AccountId, now, ct);
                break;
            case AddressHeld held:
                // The address is another account's: the one who tried is answered as for a free one, and its holder told.
                await profileRepository.TellOfAnAttemptAsync(
                    held.Holder, AddressAttempt.Registration, options.Value.AddressAttemptEmailCooldown, now, ct);
                break;
        }

        return Result.Success();
    }

    private async Task CreatePlayerAsync(RegisterCommand cmd, Guid accountId, DateTime now, CancellationToken ct)
    {
        var profile = PlayerProfile.Create(accountId, cmd.Nickname, now);

        var tokenResult = await accountService.GenerateEmailConfirmationTokenAsync(accountId, ct);
        if (tokenResult.IsSuccess)
        {
            // Decoupled delivery: raise a domain event instead of sending synchronously.
            // The event is dispatched via the transactional outbox and handled by a
            // consumer in this service, so registration never blocks on email delivery.
            // A new profile has no cooldown running; this email starts it.
            profile.RequestEmailConfirmation(cmd.Email, tokenResult.Value, cmd.ReturnUrl, options.Value.ConfirmationEmailCooldown, now);
        }

        await profileRepository.AddAsync(profile, ct);
    }
}
