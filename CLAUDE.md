# tbgp-identity-service — AI Agent Instructions

## Project Type
.NET 10 microservice — Clean Architecture / DDD / CQRS.

## Domain Responsibility
Authentication (OpenIddict/OAuth2/OIDC) + player profile management (display names, avatars, bans) + the account roles (`Admin`, `Owner`). The only service issuing JWT tokens. Product services (Chat, Game) do not store or check roles — only the `scope` claim from the JWT; this service checks its own roles for its own owner-only actions.

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **Auth:** OpenIddict 7.7.2 (Authorization Code + PKCE + refresh token + revocation), ASP.NET Core Identity, JWT Bearer
- **ORM:** EF Core 10.0, Npgsql (PostgreSQL 18; 17 at least — the built-in `C.UTF-8` collation), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox via `MassTransit.EntityFrameworkCore`)
- **Storage:** any S3-compatible object storage via `Platform.Shared.Storage` (Garage in the tests, the local stack and production); SkiaSharp for the avatars
- **CQRS:** MediatR 12.4.1 (commands/queries only, NOT notifications)
- **Validation:** FluentValidation 12.2
- **Logging:** Serilog (structured, English-only messages)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL, Redis — the platform's `ServiceTestContainers`), `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`, for the business lines), WireMock.Net (the email provider's stub) with `JsonSchema.Net` (its check against the provider's OpenAPI)

## Forbidden Patterns
- **AutoMapper** — use explicit static `FromEntity()` factory methods
- **MediatR as event bus** — `INotification` must not be used
- **Data Annotations for EF mapping** — use `IEntityTypeConfiguration<T>` exclusively
- **Custom IUnitOfWork** — `DbContext.SaveChangesAsync()` is the unit of work
- **Custom RowVersion** — PostgreSQL's `xmin`, which the platform maps on every aggregate root itself (`PlatformMapping`, with the bound of the audit columns); no configuration repeats it
- **Magic strings** — all identifiers (cache keys, error codes) must be type-safe constants/factories
- **A storage vendor's own SDK** — only the S3 API via `Platform.Shared.Storage`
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
- **Ban:** flat fields on `PlayerProfile` (IsBanned, BanReason, BannedByAdminId, BannedAtUtc, UnbannedAtUtc) — no separate entity; a reason is at most `PlayerProfile.MaxBanReasonLength` (500), one constant for the validator and the column
- **Deactivation (soft-delete):** `PlayerProfile : ISoftDeletable` (`IsDeleted`, `DeletedAtUtc`), distinct from ban (account lifecycle, not moderation). Self via `DELETE /players/me`; admin via `POST /players/{id}/deactivate` / `POST /admin/players/{id}/reactivate`. A global query filter hides deactivated profiles from reads
- **Ban / deactivation enforcement:** custom OpenIddict handler rejects token issuance/refresh for banned **or** deactivated users; the login gate (login endpoint + authorize + refresh grant) loads the profile past the soft-delete filter and rejects on `IsBanned` or `IsDeleted`
- **Roles and admin rights:** `AccountRoles.Admin` / `AccountRoles.Owner` in ASP.NET Identity are the source of truth; admin rights = Admin **or** Owner (`AccountRole.HoldsAdminRights`) — one rule for the `platform.admin` scope (`ScopeGrant`), the `isAdmin` badge and the guards. The owner is a role only (no scope of its own): owner endpoints use the `IdentityPolicies.Owner` policy — `platform.admin` in the token **and** the Owner role read from this service's database. Admins cannot ban or deactivate an admin or the owner (`Roles.Protected`, 403); the owner cannot deactivate their own account
- **Owner seed:** `OwnerSeeder` (called from Program.cs after the migrations, like the client seeder) ensures the roles and creates the one owner from the `Owner` section (`Email`, `Password`, `DisplayName`) only while no account holds the Owner role — confirmed, with a profile, never overwritten later. Production without an owner and without the section stops the start; elsewhere the seed is skipped. The section is never committed (a real secret); the local stack's dev owner comes from the AppHost
- **Visibility to players:** an account whose e-mail is not confirmed does not exist for players. The profile's `IsActivated` (set by `Activate()` when the e-mail is confirmed, in the same command, and by the owner seed) is the copy a list filters on; every player read starts from `PlayerProfileLists.Public` (the picker, `/players/{id}`, `/players/by-ids`). The picker reads partial indexes holding only the rows it shows (`ix_player_profiles_picker`, `ix_player_profiles_picker_trgm` — activated, not banned, not deactivated). Admin commands load by id (`GetByIdAsync`) and see every account; the registry's statuses: `Deactivated` > `Banned` > `Pending` > `Active`
- **Display names (`DisplayNames`):** 3 to 50 Latin letters, digits, `_`, `-`, `.` — a mixed alphabet is a forgery, a shorter name could not be found by a search; unique whatever the case through `NormalizedDisplayName` (upper case, collation `C`, unique index), which also orders the lists. A taken name is checked before the command (409 `PlayerProfile.DisplayNameTaken`); the unique index settles a race
- **The database:** UTF-8, the built-in `C.UTF-8` collation (platform libs check it before the migrations; another database stops the start). The tests start one PostgreSQL, Redis and object storage for the run (`SharedTestInfrastructure`, with `ServiceTestContainers` — the local stack's versions) and run one fixture at a time (`LevelOfParallelism(1)`); the fixtures need no cleaning between them — each writes its own accounts, names and ids, and the seeding at each start is idempotent; the first owner's seed is tested on containers of its own fixture (`OnAnUnseededPlatform`)
- **An enum in a query** is declared `EnumName<T>` (platform libs): only a member's exact name binds, the OpenAPI document lists the names, and no validator repeats it; a plain enum would also take a number
- **Index names:** an index named in the model gets its database name only through `HasDatabaseName` (otherwise the snake_case convention names it); the list tests check the index by that name
- **Token lifetime and pruning:** access tokens live `Auth:AccessTokenLifetime` (5 minutes — a ban or a revoked role reaches the services within minutes); OpenIddict's Quartz job (`UseQuartz()`) removes expired, revoked or redeemed entries older than 14 days, hourly, on the platform scheduler (`AddPlatformScheduler` — the Quartz store in this database, clustered), reading only the old entries by the creation-date indexes (`TokenPruningIndexes`)
- **Avatars:** `IAvatarImages` (Application) turns an upload into the images — `SkiaAvatarImages` (Infrastructure, SkiaSharp): the format from the content (JPEG, PNG, WebP), the dimensions from the header before decoding (at most 1024×1024; the bytes at most 512 KB, the validator), a centred square encoded anew as WebP in 64, 128, 256 pixels (no metadata survives); keys `avatars/{profileId}/{version}/{size}.webp` (`AvatarSizes`), the version a short hash of the content, the previous version removed by the upload; the bucket — the service's own, `IdentityStorage.Bucket` — created at start (`AddPlatformObjectStorage(configuration, IdentityStorage.Bucket)`); `GET /players/{id}/avatar?size=&v=` streams one size from the storage — `immutable` at the current version, `no-cache` otherwise, `nosniff`. The tests run on the platform's object storage (`TestObjectStorage`, Garage)
- **Request bodies:** at most 64 KB on any route (the platform's default, `RequestLimits`); a route that takes more declares it with `RequestSizeLimitAttribute` as its metadata — the avatar's upload (`IdentityEndpoints.AvatarUploadBytes`: `AvatarSizes.MaxSourceBytes` and room for the form) and the email templates (`EmailTemplateEndpoints.TemplateBodyBytes`, 256 KB). `RequestBodyLimitTests` lists the routes that declare more; a new one goes there
- **Access:** every route requires a signed-in caller unless it declares `.AllowAnonymous()` (the platform's fallback policy) — the account pages (`/login`, `/logout`, `/register`, `/register/sent`, `/resend-confirmation`, `/confirm-email`) and the probes do; every `/admin` route requires `PlatformPolicies.Admin` or `IdentityPolicies.Owner`. `RouteAccessTests` holds both. A route reads its caller with `IUserContext.RequireUserId()` (a token naming no account is a 401)
- **Not found is one answer:** a profile that is missing, not confirmed yet or deactivated answers the same 404 `PlayerProfile.NotFound` (`DomainErrors.PlayerProfile.NotFoundCode`) on reads and commands alike, whatever key it was looked up by — queries return a `Result`, as commands do; an avatar with nothing to show is `Avatar.NotFound`, whatever the reason. `NotFoundTests` holds it
- **Time:** the domain never reads the clock — a method that needs "now" takes it (`DateTime nowUtc`; `registeredAtUtc` where it names the moment), and the handlers and the owner seed pass the registered `TimeProvider`'s; the platform's interceptors stamp the audit fields from the same clock. The tests fix it with `FakeTimeProvider` (`ProfileClockTests`) and move it past the confirmation email's cooldown instead of editing the database
- **The shared checks:** `Platform.Shared.Build` is a global package reference — analyzers as errors, the banned APIs (no `DateTime.UtcNow`, no `Guid.NewGuid` in code), the layers' references; a line that holds Russian on purpose (test data) ends with `gitleaks:allow`
- **Exception handling:** centralized `IExceptionHandler` (`Platform.Shared.Web`) maps `ValidationException`→400 and `DomainException`→HTTP status by its `DomainErrorKind` (`NotFound`→404, `Forbidden`→403, `Unauthorized`→401, `Validation`→422, `Conflict`→409), a unique-index violation→409, a transient infrastructure failure (database, Redis, timeout)→503 + `Retry-After`, other→500 — all as RFC 7807 ProblemDetails carrying `errorCode`/`traceId`/`params`. `Result` failures go through the same envelope via `result.ToProblem(http)`. Input validation (FluentValidation, e.g. empty display name) stays `400`; a business-rule violation is `422`. `UsePlatformWeb()` runs first in the pipeline, right after `UsePlatformRequestLogging()`, so a failure anywhere below it answers the same way
- **Health checks:** `/health` (liveness, no deps) + `/ready` (readiness from the platform registrations: PostgreSQL — hard; Redis, the bus and the outbox — `degraded`, the service stays ready). The image's `HEALTHCHECK` runs the service itself with `--healthcheck` (exec form — the chiseled image has no shell): `Program.cs`'s first statement, `ReadinessProbe.RunIfAskedAsync`, asks the running process's `/ready` on the loopback and exits 0 or 1 without starting — so Docker knows the service is ready, not only started
- **Serilog:** `{Timestamp} {Level} {Message} {Properties} {Exception}` format, bootstrap logger with `try/catch/finally`; levels only from `Logging:LogLevel` (Serilog writes, it does not filter); the Seq sink beside the console sink of `appsettings.json` is named by the environment (`Serilog:WriteTo:Seq`: `Name`, `Args:serverUrl`) — required in Production, elsewhere optional (the tests ship their logs nowhere)
- **Explicit logs:** source-generated methods (`[LoggerMessage]`) — the infrastructure's in `Infrastructure/Logging/IdentityLog.cs`, the handlers' business lines in `Application/Logging/AccountLog.cs` (ban, unban, deactivation, reactivation, the admin role granted or taken: the target's `PlayerId` and `TargetUserId`; who acted is the request's `UserId`, added to every line by the platform's enricher — so a target parameter is never named `UserId`); an account is named by its id, never its e-mail, and no line carries content (a confirmation link holds a token, a ban reason is an admin's free text) — also in exception and domain-error texts
- **Settings:** `appsettings.json` holds only the service's behaviour (log levels, the retry ladder, the scheduler's name, the token and link lifetimes, the lockout, the attempt limits, the email provider's timeout, the console log), and `SettingsTests` keeps it so. The deployment's environment — the connection strings (`Default`, `redis`), `RabbitMQ:Host`, `ObjectStorage`, `Auth:PublicAddress`, `Auth:DefaultReturnUrl`, `Auth:Keys`, `DataProtection`, `Clients`, `Resend`, `Branding:Name` (the brand on the account pages — the code carries none), `Owner`, the Seq sink, `ForwardedHeaders` — comes from the environment file (`UsePlatformEnvironmentFile`, the first call after the builder: `/run/secrets/environment.json`, required in Production); the local stack gives the same keys as environment variables, the tests set them on their host (keys and certificate made in memory). Each section is checked at start (a class + validation; `Owner` only in Production, while no owner exists): a missing or invalid value stops the start with the key's name; no `localhost` fallback in code
- **HTTPS by the public address:** `Auth:PublicAddress` is the issuer of the tokens (`OpenIddictServerOptions.Issuer`, whatever address a request came in by) and the base of the confirmation link; its scheme decides, never the environment's name — https: `/connect/*` takes only https requests; a local address over plain http (the local stack) lifts it; anything else stops the start. Behind an edge proxy that takes TLS off, `ForwardedHeaders` must trust it
- **The keys of the tokens:** `Auth:Keys:Signing` and `Auth:Keys:Encryption` — RSA private keys in PEM, the same in every instance and across restarts; a key's id (`kid`) is its RFC 7638 thumbprint. No development certificates
- **The email provider's stub:** `stubs/resend/` — WireMock mappings that answer as Resend's API (`mappings/`; a failure keyed by an agreed value: the recipient `refused@stub.invalid`, the recipient `slow@stub.invalid` (accepted after five seconds — a provider that does not answer in time), the templates `missing-template`, `rejected-template`, `provider-failure`; the key `stub-resend-api-key`) and a pinned copy of Resend's OpenAPI document with its licence (`contract/`). The integration tests run WireMock.Net in process on it (`ResendStub`); `ResendStubContractTests` checks every answer against the contract (an error against Resend's documented error shape — the document has none) and that a mapping answers by itself — a status, headers and a JSON body, never a proxy or a webhook, so the stub calls nowhere wherever it runs; the sender and template tests check the requests the service sends. The local stack runs the same mappings in a container, the platform's compose release as an image of them (`stubs/resend/Dockerfile`: WireMock.Net with the mappings copied in, an unprivileged user), which the main pipeline publishes with every release of the service, under its version (`tbgp-resend-stub`). Never a fake of the SDK: it hid how the SDK reads real answers
- **Email templates:** a create or a change carries the template's `variables` (an empty list for none) — 400 under `variables` otherwise: the SDK cannot leave the field out, the provider takes no null, and an empty list would clear a template's variables
- **Key ring:** the Data Protection keys (the sign-in cookie, anti-forgery, the tokens of the emailed links) live in this database (`data_protection_keys`, `IDataProtectionKeyContext`), application name `identity-service` (`Auth/KeyRing.cs`), each encrypted under the certificate of `DataProtection:Certificate` + `DataProtection:CertificateKey` (PEM, read and checked at registration — the framework takes the certificate itself); the certificate decrypts too, no certificate store involved
- **Consumers:** the confirmation-email consumer lives in this service, retries a failure on the ladder of `Messaging:Retry` (1 s, 5 s, 15 s) and runs through the transactional inbox and outbox (`AddPlatformMassTransit<IdentityDbContext>`), so a redelivered message is handled once
- **Persistence via `SaveChangesBehavior`:** `SaveChangesAsync()` is called exactly once, at the end of a command, by the platform `SaveChangesBehavior` (registered via `AddPlatformBehaviors()`). Handlers must NOT call `SaveChangesAsync()` themselves. Queries never save. All interceptors (Audit/SoftDelete/DomainEventDispatcher) fire inside that single call.
- **Logging via `LoggingBehavior`:** entry/exit/duration of every Command/Query is logged by the platform `LoggingBehavior`. Handlers log business events only — no technical entry/exit logging in handlers.

## Auth (Authorization Code + PKCE — NOT password grant)

- **Flow:** Authorization Code + PKCE (mandatory) + refresh token. Password grant is **removed** (BFF pattern — credentials never pass through the SPA).
- **Endpoints:** `/connect/authorize`, `/connect/token`, `/connect/revoke` (RFC 7009).
- **`AuthorizationRequestHandler`** (authorize): explicitly calls `httpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme)` — **critical**: OpenIddict middleware runs BEFORE `UseAuthentication()` (via IStartupFilter), so `HttpContext.User` is NOT populated. Must authenticate the cookie explicitly.
- **Scopes:** granted = requested ∩ allowed for the client ∩ allowed for the account (`ScopeGrant`): only `admin-bff` may request `platform.admin`, and only an account with admin rights gets it — otherwise `access_denied` at authorize. **`TokenRequestHandler`** (token): the refresh grant re-checks the ban, the deactivation and the scopes the account may still hold → `invalid_grant` (RFC 6749 §5.2), on which a BFF ends the session.
- **`CreatePrincipalAsync` uses `identity.SetScopes(scopes)`** (NOT `SetClaim("scope", ...)`) — otherwise OpenIddict does NOT issue a refresh token.
- **Email confirmation gates login:** register (page) → unconfirmed → the emailed link opens `GET /confirm-email` here → login. The token comes from Identity's `DataProtectorTokenProvider`; changing the `SecurityStamp` (resend) invalidates the earlier links. At most one email per account per `Auth:ConfirmationEmailCooldown`; a link lives `Auth:EmailConfirmationTokenLifetime` and starts with `Auth:PublicAddress`. Sending is decoupled (domain event → Outbox → in-service consumer) through `IEmailSender`: `ResendEmailSender`, the Resend SDK at `Resend:ApiUrl` in every environment — Resend in production, its stub everywhere else (one path of code). The SDK runs with `ThrowExceptions = false`: a failed call comes back in its response, which the sender and the template routes read (by default it throws) — all but its client's timeout (`Resend:Timeout`, 10 seconds), which comes through as a cancellation and which the sender turns into a `TimeoutException` (logged as a provider that did not answer; the consumer retries it).
- **The pages:** registration, confirmation and sign-in are Razor components of this service (a password never passes through an app), English only for now; the JSON `/register` and `/confirm-email` are gone. A `returnUrl` is followed only when it is a local path (`ReturnUrls.Local`), and a sign-in without one lands on `Auth:DefaultReturnUrl`.
- **Logout** (`POST /logout`) only clears the login cookie (`SignOutAsync`). It does NOT revoke refresh tokens — that's the BFF's job (BFF deletes Redis session + calls `/connect/revoke`).
- **Redis — player-profile cache.** A profile is read through the platform's cache (`GetOrSetAsync`; keys `PlayerCacheKeys.ById`, `ByUser`) and evicted by both keys after the commit of every change — best effort (`AddPlatformRedisCache`: with Redis down a read goes to the database); a miss is never cached, so an account appears as soon as it is confirmed, nor a profile a write replaced while it was read. The cache policy is tested on the test run's Redis, never on a double. Refresh tokens live in the OpenIddict DB (`open_iddict_tokens`), not Redis; BFF sessions/presence are a separate, BFF-owned concern.
- **Clients seeded** by `OpenIddictClientSeeder` (static, called from Program.cs after migrations) from the `Clients` section (`UserBff`, `AdminBff`: `RedirectUri`, `ClientSecret` — the values the BFFs read): a missing client is created, an existing one brought up to the settings at every start (a new address or secret is an environment change and a restart). `user-bff` and `admin-bff`, both confidential, PKCE required, scopes `openid profile offline_access`; `admin-bff` may also request `platform.admin`.

## Naming Conventions
- Solution: `IdentityService.sln`
- Projects: `TurnBasedGame.IdentityService.Domain`, `.Application`, `.Infrastructure`, `.Api`
- Tests: `TurnBasedGame.IdentityService.Domain.Tests`, `.Integration.Tests`
- DB tables/columns: `snake_case` (e.g., `player_profiles`, `display_name`)
- Endpoints: grouped in `IdentityEndpoints.cs` and `AuthEndpoints.cs` as extension methods on `IEndpointRouteBuilder`

## Endpoints
| Method | Route | Access |
|---|---|---|
| `GET`/`POST` | `/register` | Anonymous (page; POST rate-limited per address) |
| `GET` | `/register/sent` | Anonymous (page: "check your email" + send again) |
| `POST` | `/resend-confirmation` | Anonymous (form; same answer for any address; rate-limited with `/register`) |
| `GET` | `/confirm-email?userId=&token=&returnUrl=` | Anonymous (the emailed link; confirms, then leads to sign-in) |
| `GET` | `/login` | Anonymous (renders login form) |
| `POST` | `/login` | Anonymous (sets login cookie; rate-limited per address; lockout) |
| `POST` | `/logout` | Anonymous (clears login cookie) |
| `GET` | `/connect/authorize` | OpenIddict (PKCE) |
| `POST` | `/connect/token` | OpenIddict (code/refresh exchange) |
| `POST` | `/connect/revoke` | OpenIddict (RFC 7009) |
| `GET` | `/players?limit=&before=&after=&sort=&q=` | Player (the picker: a cursor feed by name, confirmed and not banned) |
| `GET` | `/players/me` | Player |
| `GET` | `/players/{id}` | Player (404 for an unconfirmed account) |
| `GET` | `/players/by-ids?userIds=` | Player (at most 100 ids; unconfirmed accounts left out) |
| `PUT` | `/players/me/avatar` | Player (at most 512 KB, 1024×1024; answers `{ avatarVersion }`) |
| `GET` | `/players/{id}/avatar?size=64\|128\|256&v=` | Player (one size of a visible player's avatar; 404 without one) |
| `PUT` | `/players/me/display-name` | Player |
| `DELETE` | `/players/me` | Player (deactivate own account; not the owner) |
| `POST` | `/players/{id}/deactivate` | Admin (dual-access — stays under `/players`; not an admin or the owner) |
| `POST` | `/admin/players/{id}/ban` | Admin (`platform.admin`; not an admin or the owner) |
| `POST` | `/admin/players/{id}/unban` | Admin |
| `POST` | `/admin/players/{id}/reactivate` | Admin |
| `GET` | `/admin/players?page=&pageSize=&sort=&q=&status=` | Admin (the registry, deactivated included) |
| `POST` | `/admin/players/{id}/grant-admin` | Owner (`IdentityPolicies.Owner`) |
| `POST` | `/admin/players/{id}/revoke-admin` | Owner |
| `GET`/`POST`/`PATCH`/`DELETE` | `/admin/email-templates[/{id}[/publish]]` | Admin (the email provider's templates; a create or a change carries `variables`) |

## Commits & versioning
- `type(scope): description`, single line, no body, no co-author. Scope = the area in this repo: `domain`, `application`, `infrastructure`, `api`, `auth`, `email`, `avatar`, `messaging`, `caching`, `docker`, `workflows`, `deps`, `release`.
- Own SemVer in `<VersionPrefix>` (`Directory.Build.props`) + `CHANGELOG.md`. Every merge to `main` releases the service: `.github/workflows/main-pipeline.yml` runs the gate again, builds the image from the `Dockerfile` (two stages; the package-feed token is a BuildKit secret), pushes it and the email provider's stub (`stubs/resend/Dockerfile`) to GHCR (tags: the version and `sha-<commit>`) and tags the merge commit `vX.Y.Z` (annotated, its message naming each image by digest, one line each: `image <name>@<digest>`), then publishes the version's release page on GitHub (its `CHANGELOG.md` section, both images by digest, the changes since the version before); a version already tagged, or without a changelog section, stops it before anything is published — so every merge to `main` carries a new version, a dependency-only change included. Merges to `develop` are not tagged; changes gather under `## [Unreleased]`.

## Build & Test Commands
```bash
dotnet build IdentityService.sln
dotnet test IdentityService.sln
dotnet format IdentityService.sln
```