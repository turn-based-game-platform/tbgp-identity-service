using FluentValidation;
using FluentValidation.Results;
using FluentValidation.Validators;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Web;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;
using TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.ReactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.SetAdminRole;
using TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;
using TurnBasedGame.IdentityService.Application.Commands.UpdateNickname;
using TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetAvatar;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using Errors = TurnBasedGame.IdentityService.Domain.Errors.DomainErrors;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The player and the account, apart. A player is the person in the games — names, avatar, the picker — under
/// <c>/players</c>; an account is the sign-in, the roles and the account's life — closing one's own, and the admins'
/// and the owner's actions — under <c>/accounts</c> and <c>/admin/accounts</c>. Both name one id, the account's.
/// </summary>
public static class IdentityEndpoints
{
    /// <summary>The tag of the players in the API document.</summary>
    public const string PlayersTag = "Players";

    /// <summary>The tag of the accounts in the API document.</summary>
    public const string AccountsTag = "Accounts";

    /// <summary>
    /// The largest body an avatar upload takes, in bytes: the largest picture and room for the form around it (its
    /// boundaries and part headers). Past it the upload is a 413 as it is read, before the form is buffered.
    /// </summary>
    public const long AvatarUploadBytes = AvatarSizes.MaxSourceBytes + (16 * 1024);

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        // Each route declares the refusals of its handler and its domain with their codes; the platform adds those it gives
        // a route by what it is (a value it binds, a caller it requires, a body it takes, a dependency it reaches). A write
        // of a profile is under its row's version, so a concurrent write of the same profile is refused (409). Not named,
        // as no request meets them: a nickname or a display name against its rule — the validator refuses it first (400
        // under the field), the domain's guard is the account pages' and the owner's seed's; an account closed twice — a
        // closed account is one no route finds (404).
        var players = app.MapGroup("/players").WithTags(PlayersTag).RequireAuthorization();

        players.MapGet("", GetPlayers).WithName(nameof(GetPlayers));
        players.MapGet("/me", GetMyProfile).WithName(nameof(GetMyProfile))
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode);
        players.MapGet("/{id:guid}", GetPlayerById).WithName(nameof(GetPlayerById))
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode);
        players.MapGet("/by-ids", GetPlayersByIds).WithName(nameof(GetPlayersByIds));

        // The upload reads its form itself (a form bound by the framework would ask for an anti-forgery token, which an
        // app's request does not carry), so the document is told what it takes and what refuses it.
        players.MapPut("/me/avatar", UploadAvatar).WithName(nameof(UploadAvatar))
            .WithMetadata(new RequestSizeLimitAttribute(AvatarUploadBytes))
            .Accepts<IFormFile>("multipart/form-data")
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.RequestBody?.Description =
                    $"The picture, the form's `{UploadAvatarCommand.FileField}` field: a JPEG, PNG or WebP image of at most " +
                    $"{AvatarSizes.MaxSourceBytes / 1024} KB and {AvatarSizes.MaxSourcePixels}×{AvatarSizes.MaxSourcePixels} pixels.";
                return Task.CompletedTask;
            })
            .ProducesError(StatusCodes.Status400BadRequest, PlatformErrorCodes.Validation)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, PlatformErrorCodes.ConcurrencyConflict)
            .ProducesError(StatusCodes.Status413PayloadTooLarge, PlatformErrorCodes.PayloadTooLarge)
            .ProducesError(StatusCodes.Status415UnsupportedMediaType, PlatformErrorCodes.UnsupportedMediaType);
        players.MapGet("/{id:guid}/avatar", GetAvatar).WithName(nameof(GetAvatar))
            .Produces<Stream>(StatusCodes.Status200OK, AvatarSizes.ContentType)
            .Produces(StatusCodes.Status304NotModified)
            .ProducesError(StatusCodes.Status404NotFound, Errors.Avatar.NotFoundCode);
        players.MapPut("/me/nickname", UpdateNickname).WithName(nameof(UpdateNickname))
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.PlayerProfile.NicknameTakenCode, PlatformErrorCodes.ConcurrencyConflict);
        players.MapPut("/me/display-name", UpdateDisplayName).WithName(nameof(UpdateDisplayName))
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, PlatformErrorCodes.ConcurrencyConflict);

        // The caller's own account. The User BFF proxies /api/accounts/** — it has no /api/admin/** route, so the admin
        // routes below are physically unreachable through it; the Admin BFF reaches /admin/**. The policies hold either way.
        app.MapGroup("/accounts").WithTags(AccountsTag).RequireAuthorization()
            .MapDelete("/me", DeactivateAccount).WithName(nameof(DeactivateAccount))
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.Roles.OwnerCannotDeactivateCode, PlatformErrorCodes.ConcurrencyConflict);

        var accounts = app.MapGroup("/admin/accounts").WithTags(AccountsTag);

        accounts.MapGet("", GetAccounts).WithName(nameof(GetAccounts)).RequireAuthorization(PlatformPolicies.Admin);
        accounts.MapPost("/{id:guid}/ban", BanPlayer).WithName(nameof(BanPlayer)).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesError(StatusCodes.Status403Forbidden, Errors.Roles.ProtectedCode)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.PlayerProfile.AlreadyBannedCode, PlatformErrorCodes.ConcurrencyConflict);
        accounts.MapPost("/{id:guid}/unban", UnbanPlayer).WithName(nameof(UnbanPlayer)).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.PlayerProfile.NotBannedCode, PlatformErrorCodes.ConcurrencyConflict);
        accounts.MapPost("/{id:guid}/deactivate", DeactivatePlayer).WithName(nameof(DeactivatePlayer)).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesError(StatusCodes.Status403Forbidden, Errors.Roles.ProtectedCode)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, PlatformErrorCodes.ConcurrencyConflict);
        accounts.MapPost("/{id:guid}/reactivate", ReactivatePlayer).WithName(nameof(ReactivatePlayer)).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.PlayerProfile.NotDeactivatedCode, PlatformErrorCodes.ConcurrencyConflict);

        // The owner's actions — managing the admins: the owner only, the role read from this service's own account store
        // on every call.
        accounts.MapPost("/{id:guid}/grant-admin", GrantAdmin).WithName(nameof(GrantAdmin)).RequireAuthorization(IdentityPolicies.Owner)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict,
                Errors.Roles.OwnerFixedCode, Errors.Roles.NotEligibleCode, PlatformErrorCodes.ConcurrencyConflict);
        accounts.MapPost("/{id:guid}/revoke-admin", RevokeAdmin).WithName(nameof(RevokeAdmin)).RequireAuthorization(IdentityPolicies.Owner)
            .ProducesError(StatusCodes.Status404NotFound, Errors.PlayerProfile.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, Errors.Roles.OwnerFixedCode, PlatformErrorCodes.ConcurrencyConflict);

        return app;
    }

    /// <summary>Find players</summary>
    /// <remarks>
    /// The player picker: a feed read by its cursor of the players others may find — confirmed, neither banned nor
    /// closed — by nickname.
    /// </remarks>
    /// <param name="q">A part of a nickname or a display name to look for, whatever its case.</param>
    /// <param name="sort">The order: <c>nickname</c>, the default, or <c>-nickname</c>.</param>
    internal static async Task<Ok<CursorPage<PlayerProfileDto>>> GetPlayers(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] string? sort = null,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null) =>
        TypedResults.Ok(await mediator.Send(new GetPlayersQuery(new CursorPageRequest(limit, before, after, sort), q), ct));

    /// <summary>Read the caller's own profile</summary>
    /// <remarks>Read as any player's is, by the caller's id.</remarks>
    internal static async Task<Results<Ok<PlayerProfileDto>, ProblemHttpResult>> GetMyProfile(
        IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new GetPlayerByIdQuery(userContext.RequireUserId()), ct)).ToResponse(http);

    /// <summary>Read a player's profile</summary>
    /// <remarks>A player others may not see — not confirmed yet or closed — is answered as one that does not exist.</remarks>
    /// <param name="id">The player's id.</param>
    internal static async Task<Results<Ok<PlayerProfileDto>, ProblemHttpResult>> GetPlayerById(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new GetPlayerByIdQuery(id), ct)).ToResponse(http);

    /// <summary>Read several players' profiles</summary>
    /// <remarks>The profiles of the players named that others may see; an id of no such player is left out.</remarks>
    /// <param name="ids">The players' ids, at most 100.</param>
    internal static async Task<Ok<List<PlayerProfileDto>>> GetPlayersByIds(
        [FromQuery] Guid[] ids, IMediator mediator, CancellationToken ct) =>
        TypedResults.Ok(await mediator.Send(new GetPlayersByIdsQuery(ids), ct));

    /// <summary>Upload the caller's avatar</summary>
    /// <remarks>
    /// The picture is read by its content, whatever type the client claims, and made anew into WebP images of every size
    /// the avatar is read in — nothing of the source is kept; it replaces the avatar the player had. A file that is no
    /// image is refused under the form's field with <c>Avatar.NotAnImage</c>, one of too many pixels with
    /// <c>Avatar.TooLarge</c>.
    /// </remarks>
    internal static async Task<Ok<AvatarUploaded>> UploadAvatar(
        HttpRequest request, IMediator mediator, IUserContext userContext, CancellationToken ct)
    {
        var userId = userContext.RequireUserId();

        // Reading a form from a request that is not one throws InvalidOperationException (a 500); answer it as
        // the client mistake it is — 415, through the same path as any request the framework cannot bind.
        if (!request.HasFormContentType)
        {
            throw new BadHttpRequestException("The avatar must be sent as multipart/form-data.", StatusCodes.Status415UnsupportedMediaType);
        }

        var form = await request.ReadFormAsync(ct);
        var file = form.Files.GetFile(UploadAvatarCommand.FileField);
        if (file is null)
        {
            // A missing file fails like any other invalid field: the platform validation error (400), under
            // the field the form uses, in the same shape the command validator reports type and size.
            throw new ValidationException(
            [
                new ValidationFailure(UploadAvatarCommand.FileField, "File is required.")
                {
                    ErrorCode = nameof(NotEmptyValidator<object, object>)
                }
            ]);
        }

        await using var stream = file.OpenReadStream();
        return TypedResults.Ok(await mediator.Send(new UploadAvatarCommand(userId, stream), ct));
    }

    /// <summary>Read a player's avatar</summary>
    /// <remarks>
    /// One size of the avatar as a WebP image. Asked with its current version, the answer never changes and a browser keeps
    /// it for good; asked without it or with an old one, it is the current image, checked each time. Its tag is its
    /// version: a browser that names the current one is told it has it (304).
    /// </remarks>
    /// <param name="id">The player's id.</param>
    /// <param name="size">The size, in pixels: <c>64</c>, <c>128</c> (the default) or <c>256</c>.</param>
    /// <param name="v">The version of the avatar the client knows — the profile's <c>avatarVersion</c>.</param>
    internal static async Task<Results<FileStreamHttpResult, StatusCodeHttpResult, ProblemHttpResult>> GetAvatar(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct,
        [FromQuery] int size = 128, [FromQuery] string? v = null)
    {
        var held = http.Request.GetTypedHeaders().IfNoneMatch.Select(tag => tag.Tag.Value!.Trim('"')).ToList();

        // A failure is answered as every endpoint answers one; a success is the image itself, not a body.
        var result = await mediator.Send(new GetAvatarQuery(id, size, held), ct);
        if (result.ToResponse(http).Result is ProblemHttpResult problem)
        {
            return problem;
        }

        var avatar = result.Value;
        http.Response.RegisterForDispose(avatar);
        http.Response.Headers.CacheControl = v == avatar.Version
            ? "private, max-age=31536000, immutable"
            : "private, no-cache";
        var tag = new EntityTagHeaderValue($"\"{avatar.Version}\"");
        if (avatar.Image is null)
        {
            http.Response.GetTypedHeaders().ETag = tag;
            return TypedResults.StatusCode(StatusCodes.Status304NotModified);
        }

        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Stream(avatar.Image.Content, avatar.Image.ContentType, entityTag: tag);
    }

    /// <summary>Change the caller's nickname</summary>
    /// <remarks>A nickname another player holds, whatever its case, is refused.</remarks>
    /// <param name="request">The new nickname.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> UpdateNickname(
        UpdateNicknameRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UpdateNicknameCommand(userContext.RequireUserId(), request.Nickname), ct)).ToResponse(http);

    /// <summary>Change the caller's display name</summary>
    /// <remarks>A blank one clears it.</remarks>
    /// <param name="request">The new display name.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> UpdateDisplayName(
        UpdateDisplayNameRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UpdateDisplayNameCommand(userContext.RequireUserId(), request.DisplayName), ct)).ToResponse(http);

    /// <summary>Close the caller's account</summary>
    /// <remarks>
    /// The account can no longer sign in, and whatever it is signed in with ends at once; an admin may open it again. The
    /// owner's account cannot be closed.
    /// </remarks>
    internal static async Task<Results<NoContent, ProblemHttpResult>> DeactivateAccount(
        IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new DeactivateAccountCommand(userContext.RequireUserId()), ct)).ToResponse(http);

    /// <summary>List the accounts</summary>
    /// <remarks>
    /// The admins' registry, read by page: every account — not confirmed yet, banned and closed included — with its e-mail
    /// and the moderation details.
    /// </remarks>
    /// <param name="q">A part of a nickname, a display name or an e-mail address to look for, whatever its case.</param>
    /// <param name="status">Only the accounts in this status; every status without it.</param>
    /// <param name="sort">
    /// The order: <c>-registeredAt</c>, the default — the newest first — <c>registeredAt</c>, <c>nickname</c> or
    /// <c>-nickname</c>.
    /// </param>
    internal static async Task<Ok<PageResult<AdminAccountDto>>> GetAccounts(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] EnumName<PlayerStatus>? status = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminPlayersQuery(new OffsetPageRequest(page, pageSize, sort), q, status?.Value), ct);
        return TypedResults.Ok(PageResult<AdminAccountDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }

    /// <summary>Ban an account</summary>
    /// <remarks>
    /// The account can no longer sign in, and whatever it is signed in with ends at once; an admin's or the owner's
    /// account cannot be banned.
    /// </remarks>
    /// <param name="id">The account's id.</param>
    /// <param name="request">The admin's reason.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> BanPlayer(
        Guid id, BanPlayerRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new BanPlayerCommand(id, userContext.RequireUserId(), request.Reason), ct)).ToResponse(http);

    /// <summary>Lift an account's ban</summary>
    /// <remarks>The account may sign in again; the reason of its ban stays in the registry.</remarks>
    /// <param name="id">The account's id.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> UnbanPlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UnbanPlayerCommand(id), ct)).ToResponse(http);

    /// <summary>Close an account</summary>
    /// <remarks>
    /// As its owner closes it: it can no longer sign in, and whatever it is signed in with ends at once; an admin's or the
    /// owner's account cannot be closed.
    /// </remarks>
    /// <param name="id">The account's id.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> DeactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new DeactivatePlayerCommand(id), ct)).ToResponse(http);

    /// <summary>Open a closed account again</summary>
    /// <remarks>The account may sign in again.</remarks>
    /// <param name="id">The account's id.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> ReactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new ReactivatePlayerCommand(id), ct)).ToResponse(http);

    /// <summary>Make an account an admin</summary>
    /// <remarks>
    /// The owner's: only a confirmed account, neither banned nor closed, is made one; the admin's rights reach its next
    /// sign-in to the admin app. An admin already stays one.
    /// </remarks>
    /// <param name="id">The account's id.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> GrantAdmin(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: true), ct)).ToResponse(http);

    /// <summary>Take an account's admin rights</summary>
    /// <remarks>
    /// The owner's: the account's sessions of the admin app end at once. The owner's own rights do not change; a player
    /// stays one.
    /// </remarks>
    /// <param name="id">The account's id.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> RevokeAdmin(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: false), ct)).ToResponse(http);
}
