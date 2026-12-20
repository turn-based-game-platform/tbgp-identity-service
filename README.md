<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/assets/mark-dark.svg">
    <img alt="" src=".github/assets/mark-light.svg" width="96" height="96">
  </picture>
</p>

# Identity Service

Authentication and player profile microservice for the Turn-Based Game Platform. Handles OAuth2/OIDC via OpenIddict and manages players — one per account, under the account's id: their nicknames, optional display names, avatars and bans.

## Stack

- **Runtime:** .NET 10, C# 14
- **Auth:** OpenIddict 7.7.2, ASP.NET Core Identity, JWT Bearer
- **Database:** PostgreSQL 18; 17 at least — the built-in `C.UTF-8` collation (EF Core 10.0, Npgsql), xmin concurrency
- **Storage:** any S3-compatible object storage through `Platform.Shared.Storage` (Garage in the tests, the local stack and production); avatars re-encoded with SkiaSharp
- **Validation:** FluentValidation 12.2
- **CQRS:** MediatR 12.4.1
- **Logging:** Serilog (structured, English-only)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL, Redis — the platform's `ServiceTestContainers`; the object storage — `TestObjectStorage`), a fake clock (`FakeTimeProvider`)

## Architecture

Clean Architecture / DDD / CQRS — four layers:

| Layer | Project | Responsibility |
|---|---|---|
| **Domain** | `TurnBasedGame.IdentityService.Domain` | `PlayerProfile` aggregate, domain errors, repository interfaces |
| **Application** | `TurnBasedGame.IdentityService.Application` | Commands, Queries, DTOs, FluentValidation validators, MediatR pipeline |
| **Infrastructure** | `TurnBasedGame.IdentityService.Infrastructure` | EF Core `DbContext`, repository implementations, DB configurations |
| **Api** | `TurnBasedGame.IdentityService.Api` | Minimal API endpoints and the account pages, Serilog, the API document, health checks |

## Settings

`appsettings.json` holds only the service's behaviour — the log levels, the consumer retry ladder, the scheduler's name
and its jobs' schedules, the token and link lifetimes, the password lockout, the attempt limits, how long a call waits for
the email provider, the console log — and is the same everywhere. A deployment's environment comes from its environment
file, `/run/secrets/environment.json`, a JSON file shaped like `appsettings.json` and read over it when it exists,
whatever the environment's name; the local stack gives the same keys as environment variables. A missing or invalid value
stops the start, naming the key.

| Key | What |
|---|---|
| `ConnectionStrings:Default` | PostgreSQL — the accounts, the profiles, OpenIddict, the outbox, the scheduler and the key ring |
| `ConnectionStrings:redis` | Redis — the profile cache |
| `RabbitMQ:Host` | The broker |
| `ObjectStorage:ServiceUrl`, `ObjectStorage:Region`, `ObjectStorage:AccessKey`, `ObjectStorage:SecretKey` | The S3-compatible object storage of the avatars (the bucket `identity-service` is created at start; once a deployment is up, the key may create no other); the region is the one the storage is configured with |
| `Auth:PublicAddress` | This service's public address: the issuer of the tokens and the base of the confirmation link; https, or plain http only when it is local. Its scheme decides: on https `/connect/*` takes only https requests |
| `Auth:DefaultReturnUrl` | Where a sign-in without a return address lands (the player app) |
| `Auth:Keys:Signing`, `Auth:Keys:Encryption` | The keys that sign the tokens and encrypt the codes and refresh tokens — RSA private keys in PEM |
| `DataProtection:Certificate`, `DataProtection:CertificateKey` | The certificate the Data Protection keys are encrypted under in the database, and its RSA private key — PEM |
| `Clients:UserBff:RedirectUri`, `Clients:UserBff:PostLogoutRedirectUri`, `Clients:UserBff:ClientSecret`, `Clients:AdminBff:RedirectUri`, `Clients:AdminBff:PostLogoutRedirectUri`, `Clients:AdminBff:ClientSecret` | The BFFs' clients — the return address of their sign-in, the return address once their sign-out ended the sign-in here, and their secret: the values each BFF reads too |
| `Resend:ApiUrl` | The email provider's API: Resend in production, its stub elsewhere; https, or plain http only when it is local |
| `Resend:ApiKey`, `Resend:SenderName`, `Resend:SenderEmail` | The email provider's key and the sender (the name may be empty); the templates the emails are made of are the service's own setting (`Resend:Templates` in `appsettings.json`, their aliases) |
| `Branding:Name` | The platform's name on the account pages (their titles and above their headings) |
| `Owner:Email`, `Owner:Password`, `Owner:Nickname` | The owner to seed while the platform has none — required in a deployment (where its environment file is) until then; a password outside the rule (below) stops the start |
| `Serilog:WriteTo:Seq:Name`, `Serilog:WriteTo:Seq:Args:serverUrl` | The Seq sink (`Seq`) and its address — the logs go to Seq where the deployment names it |
| `ForwardedHeaders:KnownNetworks`, `ForwardedHeaders:KnownProxies` | The edge proxies whose `X-Forwarded-*` headers are trusted — behind a proxy that takes TLS off, needed for an https `Auth:PublicAddress`, and for the client's own address, by whose network the attempt limits and the password lockout count |
| `Diagnostics:ApiDocument` | `true` publishes the API document (`/openapi/v1.json`) and the page that reads it (`/scalar/v1`, Scalar — nothing sent outward), anonymous; off without the key |
| `Diagnostics:StackTraces` | `true` puts an exception's stack into its error answer — a developer's setting; off without the key |
| `Telemetry:Endpoint` | The OpenTelemetry receiver's base address (OTLP over HTTP — Seq's is `http://<seq>/ingest/otlp`): the service's spans and metrics go there; nothing is shipped without it |

## Endpoints

### Auth (OpenIddict — Authorization Code + PKCE)

| Method | Route | Access |
|---|---|---|
| `GET`/`POST` | `/register` | Anonymous (page; POST limited per client network) |
| `GET` | `/register/sent` | Anonymous (page: "check your email" + send again) |
| `POST` | `/resend-confirmation` | Anonymous (form; the same answer for any address) |
| `GET` | `/confirm-email?userId=&token=&returnUrl=` | Anonymous (the emailed link) |
| `GET` | `/login` | Anonymous (renders login form) |
| `POST` | `/login` | Anonymous (sets login cookie; limited per client network; the lockout of the account and the network) |
| `GET`/`POST` | `/account/password` | Signed in here (page: the sign-in cookie, never an app's token; POST limited with the sign-in; the lockout of the account and the network) |
| `GET`/`POST` | `/account/email` | Signed in here (page: a new address and the current password; POST limited with the sign-in; the lockout of the account and the network) |
| `GET`/`POST` | `/account/email/confirm?email=&token=` | Signed in here, to the link's account (the emailed link: the button changes the address; POST limited with the sign-in) |
| `GET` | `/account/security` | Signed in here (page: the account's passkeys) |
| `POST` | `/account/security/passkeys/ask-to-add`, `/ask-to-remove` | Signed in here (an emailed link to the account's address; limited with `/register`) |
| `GET`/`POST` | `/account/security/passkeys/add?token=`, `/remove?id=&token=` | Signed in here, to the link's account (the emailed links' pages; limited with the sign-in) |
| `POST` | `/account/security/passkeys/creation-options` | Signed in here (a new key's options for the add page's script) |
| `GET`/`POST` | `/forgot-password` | Anonymous (page; the same answer for any address; POST limited with `/register`) |
| `GET` | `/forgot-password/sent` | Anonymous (page: "check your email") |
| `GET`/`POST` | `/reset-password?userId=&token=&returnUrl=` | Anonymous (the emailed link: a new password; POST limited with the sign-in) |
| `GET`/`POST` | `/restore-email?id=&token=` | Anonymous (the e-mail change notice's link: a new password gives the previous address back; POST limited with the sign-in) |
| `GET` | `/connect/authorize` | OpenIddict (PKCE) |
| `POST` | `/connect/token` | OpenIddict (code/refresh exchange) |
| `POST` | `/connect/revoke` | OpenIddict (RFC 7009) |
| `GET` | `/connect/endsession` | OpenIddict (RP-Initiated Logout: clears the sign-in cookie, back to the client's registered post-logout address) |

### Players

| Method | Route | Access |
|---|---|---|
| `GET` | `/players?limit=&before=&after=&sort=&q=` | Player (the picker: a cursor feed by nickname; `q` — a part of the nickname or the display name) |
| `GET` | `/players/me` | Player |
| `GET` | `/players/{id}` | Player (404 for an unconfirmed account) |
| `GET` | `/players/by-ids?ids=` | Player (at most 100 ids; unconfirmed accounts left out) |
| `PUT` | `/players/me/avatar` | Player |
| `GET` | `/players/{id}/avatar?size=64\|128\|256&v=` | Player |
| `PUT` | `/players/me/nickname` | Player |
| `PUT` | `/players/me/display-name` | Player (an optional name; a blank one clears it) |
| `DELETE` | `/accounts/me` | Player (deactivate own account) |
| `GET` | `/admin/accounts?page=&pageSize=&sort=&q=&status=` | Admin (the registry, deactivated and unconfirmed included) |
| `POST` | `/admin/accounts/{id}/ban` | Admin (`platform.admin` scope) |
| `POST` | `/admin/accounts/{id}/unban` | Admin |
| `POST` | `/admin/accounts/{id}/deactivate` | Admin |
| `POST` | `/admin/accounts/{id}/reactivate` | Admin |
| `POST` | `/admin/accounts/{id}/grant-admin` | Owner |
| `POST` | `/admin/accounts/{id}/revoke-admin` | Owner |
| `GET`/`POST`/`PATCH`/`DELETE` | `/admin/email-templates[/{id}[/publish]]` | Owner (the email provider's templates; a create or a change carries `variables`) |
| `GET` | `/health` | Public (liveness, no dependencies) |
| `GET` | `/ready` | Public (readiness: PostgreSQL; Redis, the bus and the outbox only degrade it) |
| `GET` | `/version` | Public (build metadata) |

## Key Design Decisions

- **Auth flow:** Authorization Code + PKCE (mandatory) + refresh token. Password grant is **not** supported (BFF pattern — credentials never pass through the SPA).
- **Ban as flat fields** on `PlayerProfile` (no separate `PlayerBan` entity). Simpler; no append-only ban journal is needed so far.
- **The password lockout locks the pair of an account and a client network,** never the account: a client network is an
  IPv4 address or an IPv6 /64, so a stranger's guesses lock the stranger's network out, not the account's owner on
  another. Five wrong passwords in a row lock the pair for five minutes, each next lock twice as long, at most a day; a
  locked pair is answered as a wrong password; the sign-in, the password change and the e-mail change count alike, and a
  passkey's sign-in is not locked. A reset, an e-mail address given back and the operator's recovery lift every lock of the
  account; the scheduler forgets a pair a day after its last wrong password. The attempt limits count a client by the same
  network.
- **The API document** says what every route is and does, described from the service's own comments — each operation
  named and under its resource's tag (`Players`, `Accounts`, `Email templates`), each value and record described, each
  refusal naming its codes, the rules of the fields a request body carries — in the platform's one form, which its test
  holds; it leaves the account pages out (forms, not the API) and is published where the deployment says so
  (`Diagnostics:ApiDocument`). A success with nothing to say is 204. The email templates are the service's own records,
  carried over into the email provider's SDK and back by the routes — its types never cross the API.
- **Request bodies:** at most 64 KB on any route; the avatar's upload takes its picture and form, an email template
  256 KB; a larger body is a 413 as it is read.
- **Avatars:** an upload (`multipart/form-data`, at most 512 KB and 1024×1024 pixels; the player app crops and shrinks
  it first) is read by its content — JPEG, PNG or WebP, whatever type the client claims — and encoded anew as WebP in
  64, 128 and 256 pixels, so no metadata (a photo's location) and nothing embedded is kept; the images live in the
  object storage under their version (a short hash), and an upload first removes every earlier image of the player — the
  previous version and any a failed upload left; uploads of one player run one after the other, so none is refused and
  no image stays behind. `GET /players/{id}/avatar` serves one size: at the current
  version (`v`, from the profile's `avatarVersion`) cached by the browser for good (`immutable`), otherwise checked each
  time; the version comes with the cached profile and is the image's tag, so a browser holding it gets a 304 without the
  storage being read.
- **Ban / deactivation enforcement:** one gate at every way in — a sign-in by a password or a passkey, an app's authorization, a refresh — refuses a banned or deactivated account (`IsDeleted`), or one not confirmed yet, each refusal a line naming the account; a ban or a closed account also ends the sign-in here at once (a new security stamp). Deactivation (`ISoftDeletable`) is account lifecycle, distinct from ban: self via `DELETE /accounts/me`, admin via `/admin/accounts/{id}/deactivate` + `/admin/accounts/{id}/reactivate`; a global query filter hides deactivated profiles.
- **Registration, sign-in and the password change are pages of this service,** so a password never passes through an
  app. The sign-in here lives 30 minutes without use (`Auth:SignInLifetime`) and is checked against the account's
  security stamp at every use. A player signed in here changes the password on `/account/password` — the current one
  asked, the new one by the rule and not the current one; the change ends every other sign-in of the account at once:
  this service's own (the stamp), the apps' (their tokens revoked, and `identity-service.account-credentials-changed`
  ends their sessions and hub connections), while the browser that made it stays signed in. A forgotten password is
  reset by an emailed link (`/forgot-password`): one answer for any address, a link living an hour
  (`Auth:PasswordResetTokenLifetime`) and working once; the reset ends every sign-in the same way, lifts every lock and
  tells the account by a second email. An address another account holds says nothing of itself: a registration with it
  is answered as any registration, an e-mail change to it as to a free address, and the account holding it gets an
  email that someone tried, with the way to sign in or set a new password — at most one every half hour
  (`Auth:AddressAttemptEmailCooldown`). The e-mail address changes on `/account/email`: the current password asked, a
  link goes to the new address — another account's address gets no link, one link per account in
  half an hour (`Auth:EmailChangeEmailCooldown`) — and the address changes when the link's page is confirmed, signed in
  to the same account; the change ends every other sign-in the same way and tells the previous address, the new one
  masked, with a link giving it back if the change was not its owner's: a week (`Auth:EmailRevertLifetime`), once, no
  sign-in asked — its page sets a new password, makes the previous address the account's again, ends every sign-in and
  removes the passkeys added since the change; each change has a link of its own, and using one stops those of the later
  changes. An account's name is its id, never its address, so the address lives in one place. Passkeys (ASP.NET Core
  Identity's own WebAuthn) are kept on `/account/security`, at most 20: adding and removing one are each confirmed by a
  link emailed to the account's address, working signed in to the same account; the device makes a findable key, the
  person verified, no attestation asked, and the raw registration is not kept; removing a key ends the account's other
  sign-ins. Whoever lost both the mailbox and the password gets the account back from the operator: the service's
  program run with `--recover-account <account id>` on the server asks the new address on its console, makes it the
  account's, ends every sign-in, removes the passkeys and sends a link setting a new password there — no route does it.
- **Email confirmation gates login:** register → unconfirmed → the emailed link opens `/confirm-email` → login; a resend kills the earlier links, at most one email per cooldown. The email goes through Resend's API at `Resend:ApiUrl` in every environment — Resend in production, its stub everywhere else (`stubs/resend`: WireMock mappings and a pinned copy of Resend's OpenAPI document, which the tests check the stub's answers against).
- **The owner and the admins:** two roles, admin rights being either; the one owner is seeded from configuration, and only the owner makes and unmakes admins. An account whose e-mail is not confirmed does not exist for players.
- **Nicknames:** 3 to 50 Latin letters, digits, `_`, `-`, `.`, unique whatever the case; beside it an optional display
  name of the player's own — any language, at most 64 characters, not unique.
- **Passwords:** 16 to 100 characters, any of them — no rule of composition — and not an obvious one: not made mostly
  of runs (one character repeated, a sequence, a stretch of a keyboard row), not holding the nickname or the e-mail
  address's name. The registration, password and reset pages suggest a random one (their one script, `/account.js`).
- **Access tokens live 5 minutes,** so a ban or a revoked role reaches the services within minutes; expired token entries are pruned hourly on the platform scheduler.
- **UUIDv7** for all primary keys via `GuidV7.NewGuid()` from `Platform.Shared.Kernel`.
- **xmin concurrency** as the concurrency token of every aggregate.
- **`IAuditable`** on the profile — `CreatedAtUtc`/`UpdatedAtUtc` stamped by the platform's interceptor from the service's clock.

## Build & Test

Restoring takes the platform's packages from GitHub Packages, which asks for a token even for a public package — a
classic one with `read:packages`: [how to give it](https://github.com/turn-based-game-platform/tbgp-deploy#build-a-service-from-source).
The tests start their own containers: Docker must run.

```bash
dotnet build IdentityService.sln
dotnet test IdentityService.sln
```

A service runs within the whole platform: [the platform host](https://github.com/turn-based-game-platform/tbgp-platform-host)
starts every one with its environment on .NET Aspire, and [the release](https://github.com/turn-based-game-platform/tbgp-deploy#run-it-locally)
runs them from their images.

## License

AGPLv3