# tbgp-identity-service — AI Agent Instructions

## Project Type
.NET 10 microservice — Clean Architecture / DDD / CQRS.

## Domain Responsibility
Authentication (OpenIddict/OAuth2/OIDC) + player profile management (display names, avatars, bans). The only service issuing JWT tokens. Product services (Chat, Game) do not store or check roles — only `scope` claim from JWT.

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **Auth:** OpenIddict 7.7.2 (Authorization Code + PKCE + refresh token + revocation), ASP.NET Core Identity, JWT Bearer
- **ORM:** EF Core 10.0, Npgsql (PostgreSQL 16+), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox via `MassTransit.EntityFrameworkCore`)
- **Storage:** MinIO (S3 API) via `Platform.Shared.Storage`
- **CQRS:** MediatR 12.4.1 (commands/queries only, NOT notifications)
- **Validation:** FluentValidation 12.2
- **Logging:** Serilog (structured, English-only messages)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL)

## Forbidden Patterns
- **AutoMapper** — use explicit static `FromEntity()` factory methods
- **MediatR as event bus** — `INotification` must not be used
- **Data Annotations for EF mapping** — use `IEntityTypeConfiguration<T>` exclusively
- **Custom IUnitOfWork** — `DbContext.SaveChangesAsync()` is the unit of work
- **Custom RowVersion** — use PostgreSQL `xmin` via `.UseXminAsConcurrencyToken()`
- **Magic strings** — all identifiers (cache keys, error codes) must be type-safe constants/factories
- **MinIO-specific SDK** — only S3-compatible API via `Platform.Shared.Storage`
- **Direct `IPublishEndpoint` in command handlers** — events go through the platform `DomainEventDispatcherInterceptor` → Outbox. Aggregates raise `IDomainEvent`s; `IdentityDomainEventMapper` maps them to `IntegrationEvent`s (envelope filled by the interceptor)
- **`IQueryable<T>` from repositories** — return `Task<T?>` or `Task<List<T>>`
- **In-memory DB for tests** — use Testcontainers (real PostgreSQL container)
- **Controllers** — Minimal APIs only, `ControllerBase` forbidden
- **try/catch in endpoints** — centralized `IExceptionHandler` via `Platform.Shared.Web`

## Architectural Rules
- **Clean Architecture layers:** Domain (no ext deps except Kernel) → Application (MediatR + FluentValidation) → Infrastructure (EF Core, repos, external services) → Api (Minimal APIs, Program.cs DI)
- **DDD Aggregates:** state changes only through explicit methods on Aggregate Root; no public setters; no anemic models
- **Namespaces = folder hierarchy:** `TurnBasedGame.IdentityService.Domain.Entities.PlayerProfile`
- **Primary constructors** everywhere possible
- **UUIDv7 for all PKs:** `GuidV7.NewGuid()` from Kernel, never `Guid.NewGuid()`
- **Ban:** flat fields on `PlayerProfile` (IsBanned, BanReason, BannedByAdminId, BannedAtUtc, UnbannedAtUtc) — no separate entity
- **Deactivation (soft-delete):** `PlayerProfile : ISoftDeletable` (`IsDeleted`, `DeletedAtUtc`), distinct from ban (account lifecycle, not moderation). Self via `DELETE /players/me`; admin via `POST /players/{id}/deactivate` / `POST /admin/players/{id}/reactivate`. A global query filter hides deactivated profiles from reads
- **Ban / deactivation enforcement:** custom OpenIddict handler rejects token issuance/refresh for banned **or** deactivated users; the login gate (login endpoint + authorize + refresh grant) loads the profile past the soft-delete filter and rejects on `IsBanned` or `IsDeleted`
- **Avatar storage:** Identity Service owns writes (`multipart/form-data` → MinIO), reads served via YARP generic passthrough (`/media/{bucket}/{key}`)
- **Exception handling:** centralized `IExceptionHandler` (`Platform.Shared.Web`) maps `ValidationException`→400 and `DomainException`→HTTP status by its `DomainErrorKind` (`NotFound`→404, `Forbidden`→403, `Unauthorized`→401, `Validation`→422, `Conflict`→409), other→500 — all as RFC 7807 ProblemDetails carrying `errorCode`/`traceId`/`params`. `Result` failures go through the same envelope via `result.ToProblem(http)`. Input validation (FluentValidation, e.g. empty display name) stays `400`; a business-rule violation is `422`
- **Health checks:** `/health` (liveness, no deps) + `/ready` (readiness, checks PostgreSQL)
- **Serilog:** `{Timestamp} {Level} {Message} {Properties} {Exception}` format, bootstrap logger with `try/catch/finally`
- **Persistence via `SaveChangesBehavior`:** `SaveChangesAsync()` is called exactly once, at the end of a command, by the platform `SaveChangesBehavior` (registered via `AddPlatformBehaviors()`). Handlers must NOT call `SaveChangesAsync()` themselves. Queries never save. All interceptors (Audit/SoftDelete/DomainEventDispatcher) fire inside that single call.
- **Logging via `LoggingBehavior`:** entry/exit/duration of every Command/Query is logged by the platform `LoggingBehavior`. Handlers log business events only — no technical entry/exit logging in handlers.

## Auth (Authorization Code + PKCE — NOT password grant)

- **Flow:** Authorization Code + PKCE (mandatory) + refresh token. Password grant is **removed** (BFF pattern — credentials never pass through the SPA).
- **Endpoints:** `/connect/authorize`, `/connect/token`, `/connect/revoke` (RFC 7009).
- **`AuthorizationRequestHandler`** (authorize): explicitly calls `httpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme)` — **critical**: OpenIddict middleware runs BEFORE `UseAuthentication()` (via IStartupFilter), so `HttpContext.User` is NOT populated. Must authenticate the cookie explicitly.
- **`TokenRequestHandler`** (token): refresh grant re-checks ban. Maps `Admin` role → `platform.admin` scope.
- **`CreatePrincipalAsync` uses `identity.SetScopes(scopes)`** (NOT `SetClaim("scope", ...)`) — otherwise OpenIddict does NOT issue a refresh token.
- **Email confirmation gates login:** register → unconfirmed → confirm via `/confirm-email` → login. Token = native Identity `SecurityStamp`. Sending is decoupled (domain event → Outbox → in-service consumer) through `IEmailSender`: `FileEmailSender` in Development (writes the email to a local folder, nothing is sent), `ResendEmailSender` (Resend HTTP API) otherwise.
- **Logout** (`POST /logout`) only clears the login cookie (`SignOutAsync`). It does NOT revoke refresh tokens — that's the BFF's job (BFF deletes Redis session + calls `/connect/revoke`).
- **Redis — player-profile cache.** Identity uses Redis via `Platform.Shared.Caching` (cache-aside + after-commit eviction) to cache player profiles. Refresh tokens live in the OpenIddict DB (`OpenIddictTokens` table), not Redis; BFF sessions/presence are a separate, BFF-owned concern.
- **Clients seeded** by `OpenIddictClientSeeder` (static, called from Program.cs after migrations): `user-bff` (redirect `http://localhost:5200/signin-oidc`), `admin-bff` (redirect `http://localhost:5300/signin-oidc`). Both confidential, PKCE required, scopes `openid profile offline_access`.

## Naming Conventions
- Solution: `IdentityService.sln`
- Projects: `TurnBasedGame.IdentityService.Domain`, `.Application`, `.Infrastructure`, `.Api`
- Tests: `TurnBasedGame.IdentityService.Domain.Tests`, `.Integration.Tests`
- DB tables/columns: `snake_case` (e.g., `player_profiles`, `display_name`)
- Endpoints: grouped in `IdentityEndpoints.cs` and `AuthEndpoints.cs` as extension methods on `IEndpointRouteBuilder`

## Endpoints
| Method | Route | Access |
|---|---|---|
| `POST` | `/register` | Anonymous |
| `POST` | `/confirm-email` | Anonymous |
| `GET` | `/login` | Anonymous (renders login form) |
| `POST` | `/login` | Anonymous (sets login cookie) |
| `POST` | `/logout` | Anonymous (clears login cookie) |
| `GET` | `/connect/authorize` | OpenIddict (PKCE) |
| `POST` | `/connect/token` | OpenIddict (code/refresh exchange) |
| `POST` | `/connect/revoke` | OpenIddict (RFC 7009) |
| `GET` | `/players/me` | Player |
| `GET` | `/players/{id}` | Player |
| `GET` | `/players/by-ids?userIds=` | Player (resolve profiles by user ids; BFF builds the online list) |
| `PUT` | `/players/me/avatar` | Player |
| `PUT` | `/players/me/display-name` | Player |
| `DELETE` | `/players/me` | Player (deactivate own account) |
| `POST` | `/players/{id}/deactivate` | Admin (dual-access — stays under `/players`) |
| `POST` | `/admin/players/{id}/ban` | Admin (`platform.admin`) |
| `POST` | `/admin/players/{id}/unban` | Admin |
| `POST` | `/admin/players/{id}/reactivate` | Admin |
| `GET` | `/admin/players?page=&pageSize=` | Admin |

## Commits & versioning
- `type(scope): description`, single line, no body, no co-author. Scope = the area in this repo: `domain`, `application`, `infrastructure`, `api`, `auth`, `email`, `avatar`, `messaging`, `caching`, `deps`, `release`.
- Own SemVer in `<VersionPrefix>` (`Directory.Build.props`) + `CHANGELOG.md` + git tag `vX.Y.Z` when a feature/fix lands; a dependency-only bump goes under `### Dependencies` without a version bump.

## Build & Test Commands
```bash
dotnet build IdentityService.sln
dotnet test IdentityService.sln
dotnet format IdentityService.sln
```