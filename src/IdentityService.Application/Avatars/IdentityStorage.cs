namespace TurnBasedGame.IdentityService.Application.Avatars;

/// <summary>
/// The object storage this service owns: its one bucket, named after the service, holding the avatars under
/// <see cref="AvatarSizes.Folder"/>. A deployment's storage makes it, and the service's key reaches no other; the
/// service finds it at start and makes it only where it is missing (the tests' storage).
/// </summary>
public static class IdentityStorage
{
    public const string Bucket = "identity-service";
}
