using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when what an account signs in with changes, named by the account's id. Mapped to the
/// <c>identity-service.account-credentials-changed</c> integration event, on which whatever the account was signed in
/// with elsewhere ends.
/// </summary>
public sealed record AccountCredentialsChangedDomainEvent(Guid AccountId) : IDomainEvent;
