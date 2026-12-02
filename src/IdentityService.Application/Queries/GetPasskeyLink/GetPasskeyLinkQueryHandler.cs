using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPasskeyLink;

public sealed class GetPasskeyLinkQueryHandler(IPlayerProfileRepository profiles, IAccountPasskeys passkeys)
    : IRequestHandler<GetPasskeyLinkQuery, Result<AccountPasskey?>>
{
    public async Task<Result<AccountPasskey?>> Handle(GetPasskeyLinkQuery query, CancellationToken ct)
    {
        if ((await profiles.GetByIdAsync(query.AccountId, ct))?.PasskeyChangeRequestId is not { } requestId)
        {
            return DomainErrors.Account.InvalidPasskeyLink();
        }

        if (query.PasskeyId is null)
        {
            return await passkeys.IsChangeTokenValidAsync(query.AccountId, PasskeyChanges.AdditionPurpose(requestId), query.Token, ct)
                ? Result<AccountPasskey?>.Success(null)
                : DomainErrors.Account.InvalidPasskeyLink();
        }

        var passkey = await passkeys.FindAsync(query.AccountId, query.PasskeyId, ct);
        return passkey is not null
            && await passkeys.IsChangeTokenValidAsync(query.AccountId, PasskeyChanges.RemovalPurpose(requestId, query.PasskeyId), query.Token, ct)
            ? Result<AccountPasskey?>.Success(passkey)
            : DomainErrors.Account.InvalidPasskeyLink();
    }
}
