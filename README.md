# Identity Service

Authentication and player profile microservice for the Turn-Based Game Platform. Handles OAuth2/OIDC via OpenIddict and manages player display names, avatars, and bans.

## Stack

- **Runtime:** .NET 10, C# 14
- **Auth:** OpenIddict 7.7.2, ASP.NET Core Identity, JWT Bearer
- **Database:** PostgreSQL 16+ (EF Core 10.0, Npgsql), xmin concurrency
- **Storage:** MinIO (S3-compatible API via `Platform.Shared.Storage`)
- **Validation:** FluentValidation 12.2
- **CQRS:** MediatR 12.4.1
- **Logging:** Serilog (structured, English-only)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL)

## Architecture

Clean Architecture / DDD / CQRS — four layers:

| Layer | Project | Responsibility |
|---|---|---|
| **Domain** | `TurnBasedGame.IdentityService.Domain` | `PlayerProfile` aggregate, domain errors, repository interfaces |
| **Application** | `TurnBasedGame.IdentityService.Application` | Commands, Queries, DTOs, FluentValidation validators, MediatR pipeline |
| **Infrastructure** | `TurnBasedGame.IdentityService.Infrastructure` | EF Core `DbContext`, repository implementations, DB configurations |
| **Api** | `TurnBasedGame.IdentityService.Api` | Minimal API endpoints, Serilog, Swagger, health checks |

## Endpoints

### Auth (OpenIddict — Authorization Code + PKCE)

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

### Players

| Method | Route | Access |
|---|---|---|
| `GET` | `/players/me` | Player |
| `GET` | `/players/{id}` | Player |
| `GET` | `/players/by-ids?userIds=` | Player (resolve profiles by user ids; BFF builds the online list) |
| `PUT` | `/players/me/avatar` | Player |
| `PUT` | `/players/me/display-name` | Player |
| `DELETE` | `/players/me` | Player (deactivate own account) |
| `POST` | `/players/{id}/deactivate` | Admin (dual-access — stays under `/players`) |
| `POST` | `/admin/players/{id}/ban` | Admin (`platform.admin` scope) |
| `POST` | `/admin/players/{id}/unban` | Admin |
| `POST` | `/admin/players/{id}/reactivate` | Admin |
| `GET` | `/admin/players?page=&pageSize=` | Admin |
| `GET` | `/health` | Public (liveness, no dependencies) |
| `GET` | `/ready` | Public (readiness, checks PostgreSQL) |

## Key Design Decisions

- **Auth flow:** Authorization Code + PKCE (mandatory) + refresh token. Password grant is **not** supported (BFF pattern — credentials never pass through the SPA).
- **Ban as flat fields** on `PlayerProfile` (no separate `PlayerBan` entity). Simpler; no append-only ban journal is needed so far.
- **Avatar storage:** Identity Service owns writes (`multipart/form-data` → MinIO). Reads served via YARP generic passthrough (`/media/{bucket}/{key}`) — Identity Service not on the read hot path.
- **Ban / deactivation enforcement:** custom OpenIddict handler + login gate reject token issuance/refresh for banned **or** deactivated users (`IsDeleted`). Deactivation (`ISoftDeletable`) is account lifecycle, distinct from ban: self via `DELETE /players/me`, admin via `/players/{id}/deactivate` + `/admin/players/{id}/reactivate`; a global query filter hides deactivated profiles.
- **Email confirmation gates login:** register → unconfirmed → confirm via `/confirm-email` → login. In Development the confirmation email is written to a local folder (`FileEmailSender`); otherwise it is sent via Resend.
- **UUIDv7** for all primary keys via `GuidV7.NewGuid()` from `Platform.Shared.Kernel`.
- **xmin concurrency** on all tables via `.UseXminAsConcurrencyToken()`.
- **`IAuditable`** on all entities — `CreatedAtUtc`/`UpdatedAtUtc` set automatically by `SaveChangesInterceptor`.

## Build & Test

```bash
dotnet build IdentityService.sln
dotnet test IdentityService.sln
```

## License

AGPLv3