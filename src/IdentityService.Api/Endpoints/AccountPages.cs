namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The routes of the account pages — forms of this service a browser opens, and the JSON their script fetches — which are
/// not the API: the API document, which a client's types are made from, leaves them out.
/// </summary>
public static class AccountPages
{
    public static RouteGroupBuilder MapAccountPages(this IEndpointRouteBuilder app) =>
        app.MapGroup(string.Empty).ExcludeFromDescription();
}
