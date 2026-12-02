using Platform.Shared.Web;

namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// The client network of a request — an IPv4 address, an IPv6 /64 (<see cref="ClientNetworks"/>): the key of the attempt
/// limits and of the lock of a pair of an account and a network. The client address is the connection's as this service
/// sees it: behind a reverse proxy, the proxy's until forwarded headers from the known proxies are honoured (a deployment
/// setting).
/// </summary>
public static class ClientNetwork
{
    /// <exception cref="InvalidOperationException">
    /// When the connection names no client address — a host without a network connection: the limits and the locks would
    /// have nothing to count by.
    /// </exception>
    public static string Of(HttpContext http) =>
        ClientNetworks.Of(http.Connection.RemoteIpAddress)
        ?? throw new InvalidOperationException(
            "The request names no client address: the attempt limits and the password lockout are kept per client network.");
}
