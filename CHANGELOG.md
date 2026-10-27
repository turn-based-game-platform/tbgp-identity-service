# Changelog

All notable changes to the Identity Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.2.1] - 2026-10-27

### Changed

- **One JSON policy for every channel.** The service registers `AddPlatformJson()` in its composition root, so HTTP responses now follow the platform policy too: camelCase (as before), **null fields omitted**, **enums as strings**. Readers stay case-insensitive.

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.1.0** (game events gained per-player views and the full outcome; this service consumes none of them — dependency bump only).
- Bumped `Platform.Shared.*` to **1.9.0** (unified platform JSON policy: the message bus and the Redis profile cache now serialize with the platform defaults — camelCase, enums as strings, nulls omitted; readers still accept the previous form, so in-flight messages and cached entries stay readable).

## [0.2.0] - 2026-10-27

### Changed

- Product integration events now come from the new **`TurnBasedGame.Contracts`** package (moved out of `Platform.Shared.Contracts`); bumped `Platform.Shared.*` to **1.7.0**. Behaviour unchanged; the MassTransit message urn moved to the `TurnBasedGame.Contracts.*` namespace.
- **Typed error contract** (`Platform.Shared.*` **1.8.0**): failures now return RFC 7807 ProblemDetails carrying a machine-readable `errorCode`, structured `params`, and a `traceId` (matching the logs), with the HTTP status derived from the domain error's `DomainErrorKind` in one place; `Result` failures go through the same envelope via `ToProblem`. Error codes are centralized in `DomainErrors` factories (no inline strings): invalid credentials → `401`, banned/deactivated/email-unconfirmed → `403`, duplicate email → `409`. Input validation (FluentValidation) stays `400`.

## [0.1.0] - 2026-10-25

Baseline — the functionally-complete, green service at the start of continuous changelog tracking.

### Added

- **Authentication (OpenIddict 7.7.2):** Authorization Code + PKCE + refresh token + revocation (RFC 7009); password grant deliberately removed (BFF pattern — credentials never pass through the SPA). The only service issuing JWTs; the `Admin` role maps to the `platform.admin` scope.
- **Email confirmation gates login:** register → unconfirmed → confirm (`/confirm-email`, native Identity `SecurityStamp`) → login. Confirmation email decoupled via domain event → Outbox → RabbitMQ consumer in-service; `IEmailSender` abstraction (dev: file/log sender).
- **Player profiles:** `PlayerProfile` aggregate (display name, avatar, audit); self endpoints (`/players/me`, display-name, avatar) and lookup (`/players/{id}`, `/players/by-ids`).
- **Avatar storage:** writes `multipart/form-data` → MinIO via `Platform.Shared.Storage` (S3 API); reads served through the BFF/YARP passthrough (`/media/{bucket}/{key}`).
- **Ban (moderation):** flat fields on `PlayerProfile` (`IsBanned`/reason/by/at); admin `ban`/`unban`; enforced in a custom OpenIddict handler + login gate (token issuance/refresh rejected for banned users). Emits `UserBanned`.
- **Deactivation (account lifecycle, `ISoftDeletable`):** dual-access — self (`DELETE /players/me`) and admin (`/players/{id}/deactivate`), admin `reactivate`; global query filter hides deactivated profiles; login gate rejects deactivated users.
- **Admin:** paginated player listing (`/admin/players`), all admin routes require `platform.admin`.
- **Platform conventions:** EF Core 10 + Npgsql, `xmin` concurrency, UUIDv7 PKs, `IAuditable`, Redis player-profile cache (cache-aside + after-commit eviction), Serilog, `/health` + `/ready`, centralized `IExceptionHandler`.
