using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Security;
using Platform.Shared.Web;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.AddPasskey;
using TurnBasedGame.IdentityService.Application.Commands.RemovePasskey;
using TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyAddition;
using TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyRemoval;
using TurnBasedGame.IdentityService.Application.Queries.GetPasskeyLink;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The security page of one's own account — its passkeys — for the person signed in here
/// (<see cref="IdentityPolicies.SignedInHere"/>). A key is added or removed only by a link emailed to the account's address,
/// which works signed in to the same account; the page that adds one has the device make it.
/// </summary>
public static class SecurityEndpoints
{
    public static IEndpointRouteBuilder MapSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        var pages = app.MapAccountPages();

        pages.MapGet(PageLinks.AccountSecurity, OpenSecurityPage).RequireAuthorization(IdentityPolicies.SignedInHere);

        // Each sends an email to the account's own address; the cooldown is the account's, the limit the network's.
        pages.MapPost(PageLinks.AskToAddPasskey, AskToAdd)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.Registration);
        pages.MapPost(PageLinks.AskToRemovePasskey, AskToRemove)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.Registration);

        // The links' posts change what the account signs in with: the sign-in's limit (their pages only open).
        pages.MapGet(PageLinks.AddPasskey, OpenAddLink).RequireAuthorization(IdentityPolicies.SignedInHere);
        pages.MapPost(PageLinks.PasskeyCreationOptions, CreationOptions)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);
        pages.MapPost(PageLinks.AddPasskey, Add)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);
        pages.MapGet(PageLinks.RemovePasskey, OpenRemoveLink).RequireAuthorization(IdentityPolicies.SignedInHere);
        pages.MapPost(PageLinks.RemovePasskey, Remove)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> OpenSecurityPage(
        [FromQuery] EnumName<SecurityNotice>? notice, IUserContext caller, IAccountPasskeys passkeys, IOptions<AuthOptions> options,
        CancellationToken ct) =>
        SecurityPage(await passkeys.ListAsync(caller.RequireUserId(), ct), options, notice?.Value, []);

    private static async Task<IResult> AskToAdd(
        IUserContext caller, HttpContext http, IMediator mediator, IAccountPasskeys passkeys, IOptions<AuthOptions> options, CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        var result = await mediator.Send(new RequestPasskeyAdditionCommand(accountId, SignedInWithAPasskey(http)), ct);
        return result.IsSuccess
            ? Results.Redirect(PageLinks.ToAccountSecurity(SecurityNotice.AdditionLinkSent))
            : SecurityPage(await passkeys.ListAsync(accountId, ct), options, null, Messages(result), StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> AskToRemove(
        [FromForm] string? id,
        IUserContext caller,
        HttpContext http,
        IValidator<RequestPasskeyRemovalCommand> validator,
        IMediator mediator,
        IAccountPasskeys passkeys,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        var command = new RequestPasskeyRemovalCommand(accountId, id ?? string.Empty, SignedInWithAPasskey(http));
        var validation = await validator.ValidateAsync(command, ct);
        var errors = validation.IsValid
            ? Messages(await mediator.Send(command, ct))
            : [.. validation.Errors.Select(e => e.ErrorMessage)];
        return errors.Count == 0
            ? Results.Redirect(PageLinks.ToAccountSecurity(SecurityNotice.RemovalLinkSent))
            : SecurityPage(await passkeys.ListAsync(accountId, ct), options, null, errors, StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> OpenAddLink(string? token, IUserContext caller, IMediator mediator, CancellationToken ct) =>
        await LinkHoldsAsync(mediator, caller.RequireUserId(), token, passkeyId: null, ct) is not null
            ? AddPage(token!, [])
            : LinkFailed();

    private static async Task<IResult> CreationOptions(
        [FromForm] string? token, IUserContext caller, IMediator mediator, IAccountPasskeys passkeys, HttpContext http, CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        return await LinkHoldsAsync(mediator, accountId, token, passkeyId: null, ct) is not null
            ? TypedResults.Content(await passkeys.MakeCreationOptionsAsync(accountId, ct), "application/json")
            : Result.Failure(DomainErrors.Account.InvalidPasskeyLink()).ToResponse(http);
    }

    private static async Task<IResult> Add(
        [FromForm] string? token,
        [FromForm] string? name,
        [FromForm] string? credentialJson,
        IUserContext caller,
        HttpContext http,
        IValidator<AddPasskeyCommand> validator,
        IMediator mediator,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
        {
            return LinkFailed();
        }

        var command = new AddPasskeyCommand(caller.RequireUserId(), token, name, credentialJson ?? string.Empty, SignedInWithAPasskey(http));
        var validation = await validator.ValidateAsync(command, ct);
        if (!validation.IsValid)
        {
            return AddPage(token, [.. validation.Errors.Select(e => e.ErrorMessage)], StatusCodes.Status400BadRequest);
        }

        var result = await mediator.Send(command, ct);
        if (result.IsSuccess)
        {
            return Results.Redirect(PageLinks.ToAccountSecurity(SecurityNotice.Added));
        }

        return result.Errors.Any(e => e.Code == DomainErrors.Account.InvalidPasskeyLink().Code)
            ? LinkFailed()
            : AddPage(token, Messages(result), StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> OpenRemoveLink(
        string? id, string? token, IUserContext caller, IMediator mediator, CancellationToken ct) =>
        !string.IsNullOrEmpty(id) && await LinkHoldsAsync(mediator, caller.RequireUserId(), token, id, ct) is { } holds
            ? new RazorComponentResult<RemovePasskeyPage>(new { Id = id, holds.Name, Token = token })
            : LinkFailed();

    private static async Task<IResult> Remove(
        [FromForm] string? id,
        [FromForm] string? token,
        IUserContext caller,
        HttpContext http,
        IMediator mediator,
        IAccountPasskeys passkeys,
        IOptions<AuthOptions> options,
        UserManager<IdentityUser<Guid>> users,
        SignInManager<IdentityUser<Guid>> signIns,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(token))
        {
            return LinkFailed();
        }

        // An admin's key wants a sign-in with a key, which the page says; whatever else refuses it — the token, the request
        // replaced, the key gone already — the link is what does not work.
        var removed = await mediator.Send(new RemovePasskeyCommand(accountId, id, token, SignedInWithAPasskey(http)), ct);
        if (removed.IsFailure)
        {
            return removed.Errors.Any(e => e.Code == DomainErrors.Account.PasskeyChangeNeedsAPasskey().Code)
                ? SecurityPage(await passkeys.ListAsync(accountId, ct), options, null, Messages(removed), StatusCodes.Status400BadRequest)
                : LinkFailed();
        }

        // The removal ended every sign-in of the account here, this browser's too: it is issued anew under the new stamp.
        var account = await users.FindByIdAsync(accountId.ToString())
            ?? throw new InvalidOperationException($"The account {accountId} that removed a passkey does not exist.");
        await signIns.RenewSignInAsync(account);

        return Results.Redirect(PageLinks.ToAccountSecurity(SecurityNotice.Removed));
    }

    /// <summary>
    /// What a link changing the passkeys carries out, if it still holds: for an addition a key-less answer, for a removal the
    /// key; null when it does not hold.
    /// </summary>
    private static async Task<LinkHolds?> LinkHoldsAsync(
        IMediator mediator, Guid accountId, string? token, string? passkeyId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        var result = await mediator.Send(new GetPasskeyLinkQuery(accountId, token, passkeyId), ct);
        return result.IsSuccess ? new LinkHolds(result.Value?.Name) : null;
    }

    private sealed record LinkHolds(string? Name);

    /// <summary>Whether the person signed in here with one of the account's keys (the policy authenticated this cookie).</summary>
    private static bool SignedInWithAPasskey(HttpContext http) => SignInClaims.MethodOf(http.User) == SignInClaims.Passkey;

    private static List<string> Messages(Result result) => [.. result.Errors.Select(e => e.Message)];

    private static RazorComponentResult SecurityPage(
        IReadOnlyList<AccountPasskey> keys, IOptions<AuthOptions> options, SecurityNotice? notice, IReadOnlyList<string> errors,
        int statusCode = StatusCodes.Status200OK) =>
        new RazorComponentResult<AccountSecurityPage>(new { Keys = keys, Notice = notice, Errors = errors, AppUrl = options.Value.DefaultReturnUrl })
        {
            StatusCode = statusCode
        };

    private static RazorComponentResult AddPage(string token, IReadOnlyList<string> errors, int statusCode = StatusCodes.Status200OK) =>
        new RazorComponentResult<AddPasskeyPage>(new { Token = token, Errors = errors })
        {
            StatusCode = statusCode
        };

    private static RazorComponentResult LinkFailed() =>
        new RazorComponentResult<PasskeyLinkFailedPage>
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
}
