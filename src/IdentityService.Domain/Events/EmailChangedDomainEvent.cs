using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account's e-mail address was changed. Mapped to the <c>identity-service.email-change-notice-requested</c>
/// integration event, which this service's consumer turns into the email telling the previous address so — where a
/// stranger who took the account would be seen — naming the new one masked (<see cref="Entities.EmailAddresses.Masked"/>).
/// </summary>
public sealed record EmailChangedDomainEvent(Guid AccountId, string PreviousEmail, string MaskedNewEmail) : IDomainEvent;
