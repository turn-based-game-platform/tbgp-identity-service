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
    : IRequestHandler<RegisterCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterCommand cmd, CancellationToken ct)
    {
        // A taken name is said before an account is made; two registrations racing for one name end at the unique
        // index (409) all the same.
        if (await profileRepository.IsDisplayNameTakenAsync(cmd.DisplayName, ct: ct))
        {
            return Result<Guid>.Failure(DomainErrors.PlayerProfile.DisplayNameTaken(cmd.DisplayName));
        }

        var accountResult = await accountService.RegisterAsync(cmd.Email, cmd.Password, ct);
        if (accountResult.IsFailure)
        {
            return Result<Guid>.Failure(accountResult.Errors);
        }

        var userId = accountResult.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var profile = PlayerProfile.Create(userId, cmd.DisplayName, now);

        var tokenResult = await accountService.GenerateEmailConfirmationTokenAsync(userId, ct);
        if (tokenResult.IsSuccess)
        {
            // Decoupled delivery: raise a domain event instead of sending synchronously.
            // The event is dispatched via the transactional outbox and handled by a
            // consumer in this service, so registration never blocks on email delivery.
            // A new profile has no cooldown running; this email starts it.
            profile.RequestEmailConfirmation(cmd.Email, tokenResult.Value, cmd.ReturnUrl, options.Value.ConfirmationEmailCooldown, now);
        }

        await profileRepository.AddAsync(profile, ct);

        return Result<Guid>.Success(userId);
    }
}
