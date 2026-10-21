using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.Register;

public sealed class RegisterCommandHandler(
    IAccountService accountService,
    IPlayerProfileRepository profileRepository)
    : IRequestHandler<RegisterCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterCommand cmd, CancellationToken ct)
    {
        var accountResult = await accountService.RegisterAsync(cmd.Email, cmd.Password, ct);
        if (accountResult.IsFailure)
        {
            return Result<Guid>.Failure(accountResult.Errors);
        }

        var userId = accountResult.Value;
        var profile = PlayerProfile.Create(userId, cmd.DisplayName);

        var tokenResult = await accountService.GenerateEmailConfirmationTokenAsync(userId, ct);
        if (tokenResult.IsSuccess)
        {
            // Decoupled delivery: raise a domain event instead of sending synchronously.
            // The event is dispatched via the transactional outbox and handled by a
            // consumer in this service, so registration never blocks on email delivery.
            profile.RequestEmailConfirmation(userId, cmd.Email, tokenResult.Value);
        }

        await profileRepository.AddAsync(profile, ct);

        return Result<Guid>.Success(userId);
    }
}
