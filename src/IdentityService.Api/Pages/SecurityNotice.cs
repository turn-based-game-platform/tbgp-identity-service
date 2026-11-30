namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>What the security page tells on its way back from a change of the passkeys.</summary>
public enum SecurityNotice
{
    AdditionLinkSent,
    RemovalLinkSent,
    Added,
    Removed
}
