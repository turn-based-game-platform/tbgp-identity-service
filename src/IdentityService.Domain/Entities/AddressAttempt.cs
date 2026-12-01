namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>What someone tried with an address another account holds — which the account is told of.</summary>
public enum AddressAttempt
{
    /// <summary>A registration with the address.</summary>
    Registration,

    /// <summary>A change of another account's e-mail address to it.</summary>
    EmailChange
}
