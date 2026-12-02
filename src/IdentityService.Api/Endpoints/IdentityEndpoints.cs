using FluentValidation;
using FluentValidation.Results;
using FluentValidation.Validators;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Platform.Shared.Kernel.Paging;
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

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The player and the account, apart. A player is the person in the games — names, avatar, the picker — under
/// <c>/players</c>; an account is the sign-in, the roles and the account's life — closing one's own, and the admins'
/// and the owner's actions — under <c>/accounts</c> and <c>/admin/accounts</c>. Both name one id, the account's.
/// </summary>
public static class IdentityEndpoints
{
    /// <summary>
    /// The largest body an avatar upload takes, in bytes: the largest picture and room for the form around it (its
    /// boundaries and part headers). Past it the upload is a 413 as it is read, before the form is buffered.
    /// </summary>
    public const long AvatarUploadBytes = AvatarSizes.MaxSourceBytes + (16 * 1024);

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var players = app.MapGroup("/players").WithTags("Players");

        players.MapGet("", GetPlayers).RequireAuthorization();
        players.MapGet("/me", GetMyProfile).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status404NotFound);
        players.MapGet("/{id:guid}", GetPlayerById).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status404NotFound);
        players.MapGet("/by-ids", GetPlayersByIds).RequireAuthorization();

        // The upload reads its form itself (a form bound by the framework would ask for an anti-forgery token, which an
        // app's request does not carry), so the document is told what it takes and what refuses it.
        players.MapPut("/me/avatar", UploadAvatar).RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(AvatarUploadBytes))
            .Accepts<IFormFile>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        players.MapGet("/{id:guid}/avatar", GetAvatar).RequireAuthorization()
            .Produces<Stream>(StatusCodes.Status200OK, AvatarSizes.ContentType)
            .Produces(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound);
        players.MapPut("/me/nickname", UpdateNickname).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        players.MapPut("/me/display-name", UpdateDisplayName).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // The caller's own account. The User BFF proxies /api/accounts/** — it has no /api/admin/** route, so the admin
        // routes below are physically unreachable through it; the Admin BFF reaches /admin/**. The policies hold either way.
        app.MapGroup("/accounts").WithTags("Accounts")
            .MapDelete("/me", DeactivateAccount).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var accounts = app.MapGroup("/admin/accounts").WithTags("Accounts");

        accounts.MapGet("", GetAccounts).RequireAuthorization(PlatformPolicies.Admin);
        accounts.MapPost("/{id:guid}/ban", BanPlayer).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        accounts.MapPost("/{id:guid}/unban", UnbanPlayer).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        accounts.MapPost("/{id:guid}/deactivate", DeactivatePlayer).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        accounts.MapPost("/{id:guid}/reactivate", ReactivatePlayer).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // The owner's actions — managing the admins: the owner only, the role read from this service's own account store
        // on every call.
        accounts.MapPost("/{id:guid}/grant-admin", GrantAdmin).RequireAuthorization(IdentityPolicies.Owner)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        accounts.MapPost("/{id:guid}/revoke-admin", RevokeAdmin).RequireAuthorization(IdentityPolicies.Owner)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> GrantAdmin(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: true), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeAdmin(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: false), ct)).ToResponse(http);

    // The caller's own profile is read as any player's is, by the one id: an account that is not activated cannot
    // sign in, so it never asks.
    private static async Task<Results<Ok<PlayerProfileDto>, ProblemHttpResult>> GetMyProfile(
        IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new GetPlayerByIdQuery(userContext.RequireUserId()), ct)).ToResponse(http);

    private static async Task<Results<Ok<PlayerProfileDto>, ProblemHttpResult>> GetPlayerById(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new GetPlayerByIdQuery(id), ct)).ToResponse(http);

    private static async Task<Ok<List<PlayerProfileDto>>> GetPlayersByIds(
        [FromQuery] Guid[] ids, IMediator mediator, CancellationToken ct) =>
        TypedResults.Ok(await mediator.Send(new GetPlayersByIdsQuery(ids), ct));

    // The player picker: a cursor feed of players to find and invite (banned and deactivated excluded).
    private static async Task<Ok<CursorPage<PlayerProfileDto>>> GetPlayers(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] string? sort = null,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null) =>
        TypedResults.Ok(await mediator.Send(new GetPlayersQuery(new CursorPageRequest(limit, before, after, sort), q), ct));

    private static async Task<Ok<AvatarUploaded>> UploadAvatar(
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

    // One size of a player's avatar. Asked with its current version (`v`, from the profile), the answer never changes,
    // and a browser keeps it for good; asked without it or with an old one, it is the current image, checked each time.
    // Its tag is its version, which names its content: a browser holding the current one is told so (304), the storage
    // not asked.
    private static async Task<Results<FileStreamHttpResult, StatusCodeHttpResult, ProblemHttpResult>> GetAvatar(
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

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateNickname(
        UpdateNicknameRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UpdateNicknameCommand(userContext.RequireUserId(), request.Nickname), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateDisplayName(
        UpdateDisplayNameRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UpdateDisplayNameCommand(userContext.RequireUserId(), request.DisplayName), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> DeactivateAccount(
        IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new DeactivateAccountCommand(userContext.RequireUserId()), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> DeactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new DeactivatePlayerCommand(id), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> ReactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new ReactivatePlayerCommand(id), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> BanPlayer(
        Guid id, BanPlayerRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new BanPlayerCommand(id, userContext.RequireUserId(), request.Reason), ct)).ToResponse(http);

    private static async Task<Results<NoContent, ProblemHttpResult>> UnbanPlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
        (await mediator.Send(new UnbanPlayerCommand(id), ct)).ToResponse(http);

    private static async Task<Ok<PageResult<AdminAccountDto>>> GetAccounts(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] EnumName<PlayerStatus>? status = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminPlayersQuery(new OffsetPageRequest(page, pageSize, sort), q, status?.Value), ct);
        return TypedResults.Ok(PageResult<AdminAccountDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }
}
