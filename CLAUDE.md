# tbgp-identity-service — AI Agent Instructions

## Project Type
.NET 10 microservice — Clean Architecture / DDD / CQRS.

## Domain Responsibility
Authentication (OpenIddict/OAuth2/OIDC) + player profile management (display names, avatars, bans). The only service issuing JWT tokens. Product services (Chat, Game) do not store or check roles — only `scope` claim from JWT.

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **Auth:** OpenIddict 6.1, ASP.NET Core Identity, JWT Bearer
- **ORM:** EF Core 10.0, Npgsql (PostgreSQL 16+), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox via `MassTransit.EntityFrameworkCore`)
- **Storage:** MinIO (S3 API) via `Platform.Shared.Storage`
- **CQRS:** MediatR 12.4 (commands/queries only, NOT notifications)
- **Validation:** FluentValidation 11.11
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
- **Ban enforcement:** custom OpenIddict handler rejects token issuance/refresh for banned users
- **Avatar storage:** Identity Service owns writes (`multipart/form-data` → MinIO), reads served via YARP generic passthrough (`/media/{bucket}/{key}`)
- **Exception handling:** `IExceptionHandler` maps `ValidationException`→400, `DomainException`→404/409, other→500
- **Health checks:** `/health` (liveness, no deps) + `/ready` (readiness, checks PostgreSQL)
- **Serilog:** `{Timestamp} {Level} {Message} {Properties} {Exception}` format, bootstrap logger with `try/catch/finally`
- **Persistence via `SaveChangesBehavior`:** `SaveChangesAsync()` is called exactly once, at the end of a command, by the platform `SaveChangesBehavior` (registered via `AddPlatformBehaviors()`). Handlers must NOT call `SaveChangesAsync()` themselves. Queries never save. All interceptors (Audit/SoftDelete/DomainEventDispatcher) fire inside that single call.
- **Logging via `LoggingBehavior`:** entry/exit/duration of every Command/Query is logged by the platform `LoggingBehavior`. Handlers log business events only — no technical entry/exit logging in handlers.

## Naming Conventions
- Solution: `IdentityService.sln`
- Projects: `TurnBasedGame.IdentityService.Domain`, `.Application`, `.Infrastructure`, `.Api`
- Tests: `TurnBasedGame.IdentityService.Domain.Tests`, `.Integration.Tests`
- DB tables/columns: `snake_case` (e.g., `player_profiles`, `display_name`)
- Endpoints: grouped in `IdentityEndpoints.cs` as extension methods on `IEndpointRouteBuilder`

## Endpoints
| Method | Route | Access |
|---|---|---|
| `GET` | `/players/me` | Player |
| `GET` | `/players/{id}` | Player |
| `GET` | `/players/online` | Player |
| `PUT` | `/players/me/avatar` | Player |
| `POST` | `/players/{id}/ban` | Admin (`platform.admin`) |
| `POST` | `/players/{id}/unban` | Admin |
| `GET` | `/admin/players?page=&pageSize=` | Admin |

## Build & Test Commands
```bash
dotnet build IdentityService.sln
dotnet test IdentityService.sln
dotnet format IdentityService.sln
```