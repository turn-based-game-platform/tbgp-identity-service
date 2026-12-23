# Changelog

All notable changes to the Identity Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.9.2] - 2026-12-23

### Changed

- CI: the pull request's checks and the release on a merge to `main` are the platform's own, one for every process —
  the organization's `.github`, called by its commit.
- CI: on the shared pipelines **2.0.0** — a pull request to `main` checks the version its merge would release; a
  release runs its gate with a token that only reads, stops on a version tagged on another commit, one not above the
  last or one whose release before never ran, and on a run again of its own commit finishes one cut short (only a
  missing page is made).

### Security

- **The workflows call every action by its commit**, not by a tag its author could move to other code, its version in
  a comment; Dependabot proposes the next one by a pull request (`.github/dependabot.yml`).
- **No long-lived token in the pipelines:** the platform's packages are read with the run's own token, not a personal
  access token kept as a secret.
- **Both images carry the attestation of their build** — the service's and the email provider's stub's
  (`actions/attest`, a provenance the release signs with the run's own identity, kept by GitHub): that the image is
  this workflow's build of this commit —
  `gh attestation verify oci://<the image>@<its digest> --owner turn-based-game-platform`.

### Dependencies

- **Platform.Shared 1.41.0** (breaking), past 1.39.2: the C# style comes with the shared checks — a namespace
  file-scoped and every statement's body in braces are errors, `var` and a primary constructor are suggested — where
  `.editorconfig` held it so far; a vulnerable package, transitive ones too, fails the restore — its settings are in
  `Directory.Packages.props`, as a restore reads none of a package's — and the shared checks hold them and
  `.editorconfig` to the platform's text. The code is the same.
- The build image `sdk:10.0.405-resolute` at the digest it was rebuilt under: the same SDK, the base system's updates.

## [0.9.1] - 2026-12-19

### Security

- **On the .NET security servicing release 10.0.16** (from 10.0.15; CVE-2026-128145, a denial of service): the
  platform's libraries 1.39.2, the .NET packages and the EF tool 10.0.16, the SDK 10.0.405, the runtime image
  `aspnet:10.0.16`, by digest.

### Changed

- **The image holds its own platform's files alone:** restored and published for the platform it is built for
  (`-a $TARGETARCH`), it no longer carries the avatars' image library for every platform the package ships (Windows'
  with its debug symbols among them) — about 350 MB instead of about 990 MB.
- The pull request's checks run with a token that reads the repository and nothing else.

## [0.9.0] - 2026-12-08

### Security

- **Nicknames kept for the platform:** a player may no longer register or rename themselves as admin, administrator,
  moderator, support, system, owner, root, staff or official, in any case — a 400 `PlayerProfile.NicknameReserved` under
  `nickname`, on the registration page too. The owner configured for the platform is seeded whatever their nickname.

### Added

- **The sign-in's security lines:** each refusal of a sign-in is a line saying why, naming the account it was for. As
  Warnings: an address no account holds (naming nothing), a wrong password, a password refused while its pair of an
  account and a network is locked, a passkey's answer that did not hold, a pair locked by a row of wrong passwords (until
  when), a banned or deactivated account trying to get in — by its password, a passkey, an app's authorization or a
  refresh of its tokens. An account not confirmed yet, a newcomer's way, at Information. The client's address stays the
  request line's, in the same trace; no line carries an address or a password.

### Changed

- **The email templates speak the service's own contract, its fields renamed:** the owner's template routes answered
  and took the email provider's SDK types as they were — the SDK's names (`from`, `published_at`, a variable's `key`, a
  type in lower case) and every change of its shape. They answer and take the service's own records now
  (`EmailTemplateSummary`, `EmailTemplate`, `EmailTemplateContent`, `EmailTemplateVariable`), which the route carries over
  into the provider's terms and back: a template's `sender`, its `replyTo`, its moments in UTC (`createdAtUtc`,
  `updatedAtUtc`, `publishedAtUtc`), whether it changed since it was published (`hasUnpublishedChanges`), a variable's
  `name` and `type`, a status and a type by their names (`Draft`, `Published`; `String`, `Number`, `Boolean`, `Object`,
  `List`); a template made is answered as its `templateId`. The provider's version id is not passed on — no route takes
  it — nor a variable's fallback value, which the SDK writes and reads under a name the provider does not use, so it never
  reached the provider.
- **A player's and an account's answers name every member required:** as the service always writes them (a null where
  there is no value), so a client's generated type makes none of them optional; each member is described. The JSON is
  the same.
- **One line for a sent email:** the consumer's, naming the account the email went to, at Information; the provider's
  acceptance with its id of the email is a detail at Debug. A refused email is a Warning at each attempt, as one the
  provider did not answer: the consumer retries it, and the bus writes the final failure once, as an Error.
- **OpenIddict's lines start at Warning:** it wrote a line at Information for every request it handled — the endpoint it
  matched, the request it read — so each sign-in and refresh filled the log; the service's own lines tell them.
- **An avatar's read asks less:** its version comes with the player's cached profile, not from the database each time,
  and the image's tag (`ETag`) is that version — a browser naming the current one is answered 304 without the storage
  being read (it was read first, then the 304 sent).

### Fixed

- **An emailed link posted twice at once:** a button pressed twice sent the form twice, both posts passed the link's
  checks, and the second ended in a conflict (409) or an error page while the change was made — for a passkey added or
  removed, a password reset and an address given back. The link's command now holds the account (the way back, its own
  record) first: the second post waits and is answered as a link that does not work.
- **No avatar image stays in the storage for good:** an upload whose commit failed left its images there, named by no
  profile, and the next upload removed only the profile's version. An upload now first removes every image of the
  player, so what a failed one left goes with the next.
- **An account confirmed as the unconfirmed ones are removed stays:** the removal read which players had expired, then
  deleted them and their accounts by id without asking again, so an account confirmed in between was deleted with its
  player. Each delete now asks again, and an account goes only with its player.
- **A ban or a closed account ends the sign-in here at once:** neither changed the account's security stamp, so its
  sign-in cookie lived on — up to its half hour without use — and its own account's pages (the password, the address,
  the passkeys) stayed open to it; the apps were closed to it already. Both now renew the stamp.
- **Avatars uploaded at once:** two uploads of one player both read the version before them; one was refused (409) and
  its images stayed in the storage for good. An upload now holds the player's avatar first, so they run one after the
  other, each replacing the version before it.
- **Instances starting together seed one at a time:** the seeds at start — the apps' clients with their scopes, the
  roles with the owner — each run in one transaction under a lock of their own. Two instances starting on an empty
  database both found nothing and both wrote, and one start failed on a unique index (no duplicate was ever kept).

### Dependencies

- **Resend 0.30.0**, past 0.23.0: nothing the service uses changed — its emails and the templates go and come back as
  before, and the provider's published contract is the same for them. The SDK takes the patched web utilities itself
  (10.0.15), so the service's own pin of them goes. A template variable's fallback value it still writes under a name
  the provider does not use, so the service still does not carry it.
- **Platform.Shared 1.39.1** (1.39.0 breaking), past 1.38.1: the service's spans and metrics go to the receiver its
  environment names (`Telemetry:Endpoint`) — a request a trace of its steps: its outgoing calls, its database commands,
  the messages it sends and consumes; a probe and a background poll none — and its metrics: the runtime's, the
  requests', the database's, the bus's. Its own reference to OpenTelemetry's hosting package goes: the libraries bring
  it. A client gone while the service answers it with an error is a closed request (499), no longer two Errors and a
  request line "responded 500".
- **TurnBasedGame.Contracts 1.4.0**, past 1.3.0: every event described; the events are the same.
- **Platform.Shared 1.38.1** (1.37.0 breaking), past 1.36.0: the API document says what every route is and does — each
  operation named (`GetPlayers`, `BanPlayer`, `ListTemplates`, …) and described from the service's own comments, under the
  tag of its resource (`Players`, `Accounts`, `Email templates` — was `Email Templates`); each value of a route, a query
  and a body described, the lists' bounds stated, the avatar's form too; every record described, member by member, an
  account's status with its values; each refusal naming its codes — the domain's (`PlayerProfile.NotFound`,
  `Roles.Protected`, `PlayerProfile.NicknameTaken`, …), the templates' (`EmailTemplate.NotFound`,
  `EmailTemplate.Rejected`) and the platform's (`General.ConcurrencyConflict` — a concurrent write of the same profile,
  `General.UpstreamFailure` — the email provider failing); a 422 no request met — a nickname's or a display name's, which
  the validator refuses first as a 400 under the field — is named no more; who may call each — an access token this
  service issues — in the platform's one form, which its test holds. Its page is Scalar at `/scalar/v1`, sending nothing
  outward, where it was Swagger UI at `/swagger`; a readiness check's status is the platform's type — what `/ready`
  writes is the same.
- **Platform.Shared 1.36.0**, past 1.35.0: every run of a scheduled job — the removal of unconfirmed accounts, of
  expired e-mail reverts and of forgotten lockouts, the token pruning — is a trace of its own, and its end is written at
  Information, so whether a job ran shows in the log. The API document's check takes the avatar's image as the body it
  is, so its test keeps no exception for it. The HTTP client factory writes from Warning: a call to the email provider no
  longer leaves its four lines at Information. The keys the service makes sort in the order it made them, within one
  millisecond too.

## [0.8.0] - 2026-12-02

### Security

- **Wrong passwords lock the pair of an account and a client network, not the account:** a stranger's guesses locked the
  account's owner out everywhere. A client network is an IPv4 address or an IPv6 /64 — the prefix one home or device is
  given, inside which a client takes any address. Five wrong passwords in a row lock the pair for five minutes, each next
  lock of the pair twice as long, at most a day (`Auth:Lockout`: `MaxFailedAttempts`, `Duration`, `MaxDuration`); a locked
  pair is answered as a wrong password, and the right password forgets the pair's wrong ones. The sign-in, the password
  change and the e-mail change count alike; a passkey's sign-in is not locked. A password reset, an e-mail address given
  back and the operator's recovery lift every lock of the account. The scheduler forgets a pair a day after its last wrong
  password (`Auth:Lockout:ForgetAfter`; `Scheduler:Jobs:forget-password-lockouts:Cron`, hourly), its locks with it. The
  account system's own lockout counts nothing any more. A table of its own (the schema regenerated, as before the first
  release).
- **The attempt limits count a client by its network:** an IPv6 client is counted by its /64, so taking another address of
  it no longer brings a new budget.
- **An e-mail change is undone from the previous address:** the email telling the previous address of a change now
  carries a link giving it back if the change was not its owner's — for a week (`Auth:EmailRevertLifetime`), once, and
  without a sign-in, since whoever changed the address may have changed the password too (`/restore-email`). Opening it
  changes nothing; its button, with a new password, makes the previous address the account's again, confirmed, ends every
  sign-in of the account and revokes its tokens, and removes the passkeys added since the change — a key from before it
  stays. Each change has a way back of its own: using one stops those of the later changes, never an earlier one's; an
  address another account took since is not given back, and nothing changes. The account keeps the link's token as a
  hash only, and the scheduler removes a change's record once its week is over, used or not
  (`Scheduler:Jobs:remove-expired-email-reverts:Cron`, hourly). The notice's template gains a variable, `revertUrl`. A
  table of its own (the schema regenerated, as before the first release).
- **A taken address is answered as a free one, and its holder is told:** registering with an address another account
  holds no longer says so on the page (`Account.EmailAlreadyExists` is gone) — it leads on to "check your email" as any
  registration does, nothing is made, and the account holding the address gets an email saying someone tried, with the
  way to sign in or set a new password; asking to change one's own address to it is answered as before and tells the
  holder the same way. One template for both (`Resend:Templates:AddressAttemptNotice`, its words of what was tried
  filled in), at most one such email per account every half hour (`Auth:AddressAttemptEmailCooldown` — the emails are a
  provider's limited budget), and only to an account a password reset serves (with a player, not banned). A registration
  hashes the password whatever the address, so the time tells nothing either. A new column of the player (the schema
  regenerated, as before the first release).
- **An account never confirmed lives a week:** the scheduler removes, every hour, an account whose address was not
  confirmed within `Auth:UnconfirmedAccountLifetime` (7 days) of its registration, with its player — its address and
  nickname are free again, so nobody holds someone else's address or name for good (a partial index of the unconfirmed
  accounts; the schema regenerated, as before the first release).
- **An address someone registered before its owner passes to the owner by a password reset:** "Forgot your password?"
  sends the link to an unconfirmed account too, and the reset confirms the address — the link proves the mailbox — so
  whoever registered it without the mailbox, who could not sign in, no longer knows the password either; the player shows
  to the others from then on.
- **The admin app only for a sign-in with a passkey:** the admin scope (`platform.admin`) is granted to an account with
  admin rights signed in here with one of its keys — a password, or a mailbox that resets it, no longer opens the admin
  app (`access_denied`); a refresh keeps the scope, as the refresh token keeps how the account signed in. The sign-in page
  of the admin app's request offers the key alone, and the way to a first one: signing in to the account to add it.
- **The keys of an account with admin rights change only in a sign-in with one of them** (its first comes by the emailed
  link, as anyone's): asking to add or remove one, and carrying out its link, signed in with the password is refused,
  saying why — the link is kept. A mailbox alone could otherwise reset the password, remove the keys by their links and
  add its own as a "first" one.
- **Admin rights only for a confirmed account:** the owner could make an account whose e-mail address nobody had
  confirmed an admin; it is refused now as a banned or deactivated one is (409 `Roles.NotEligible`).
- **The sign-in here is checked against the account at every use:** its cookie carries the account's security stamp,
  compared at each sign-in of an app, so a changed password, reset or e-mail address will end every other sign-in at
  once. The cookie carried no stamp: Identity's check, every 30 minutes, refused it then, and until then a sign-in in
  someone else's browser outlived such a change. It lives `Auth:SignInLifetime` without use — 30 minutes, as it did by
  accident before.

### Added

- **An account given back by the operator's command:** a person who lost both the mailbox and the password — the
  owner, or a player the owner checked apart from the platform — gets the account back by a command run on the server
  in the service's container (`--recover-account <account id>`): it asks the new address twice on its console (never on
  the command line), makes it the account's, confirmed, ends every sign-in of the account, revokes its tokens, removes
  its passkeys and sends a link setting a new password to the new address; an address another account holds is refused,
  and a recovery is a Warning of the log naming the account by its id. No route does it: access to the server is the
  barrier.
- **The identity token names how and when the account signed in:** `amr` — `pwd` for the password, `pop` for a passkey —
  and `auth_time`, the sign-in's own record, which the sign-in here keeps as it is used (every use checks the account and
  issues its cookie anew, which made the cookie's issue time no record of it), renews after a change of what the account
  signs in with and a refresh keeps.
- **An app may ask for a sign-in made anew:** `prompt=login`, or one younger than `max_age` seconds — the sign-in page
  again, even signed in here, then back to the app; a signed-in browser asked for neither goes straight through as
  before, and `prompt=none` with neither a sign-in nor a young enough one is told `login_required`.
- **A sign-in with a passkey** on the sign-in page: no address or password asked — the device offers the keys it keeps
  for this site — through the sign-in's gate (a banned or closed account is refused) but the password's lockout, which a
  key cannot be guessing. The key's sign count is kept (a copied key is refused) and its last sign-in, shown on the
  security page (a table of its own, gone with the key; the schema regenerated). A password reset leaves the keys.
- **Passkeys on the account's security page** (`/account/security`, signed in here): the account's keys with their names
  and when each was added, at most 20. Adding a key and removing one are each confirmed by a link emailed to the account's
  address (`Resend:Templates`: `PasskeyAddition`, `PasskeyRemoval`), which works signed in to the same account: the
  adding link's page has the device make the key (the platform's built-in WebAuthn ceremony, from the account pages'
  script), the removing link's page removes it by its button. One request at a time — a new one stops the earlier link,
  a done one its own — and one such email a minute (`Auth:PasskeyChangeEmailCooldown`). A key is made findable by the
  device itself, the person verified on it, and no attestation is asked; the account keeps its public key, id, name,
  dates, sign count and flags — never the raw registration, which may name the device. Removing a key ends every other
  sign-in of the account at once, as a password change does; adding one leaves them. The account system's schema gains
  its passkeys' table and the player two columns (the schema regenerated, as before the first release).
- **A player changes the e-mail address** on a page of this service, `/account/email`, signed in here: the current
  password, then the new address, to which a link goes — another account's address is answered alike and gets nothing,
  and an account gets one such link every half hour, whatever the address (`Auth:EmailChangeEmailCooldown`: the emails
  are a provider's limited budget). The address changes when the link's page is confirmed by its button, signed in to
  the same account — the owner of a mistyped address, a mail scanner or a leaked link changes nothing; the link lives as
  a confirmation link does and works once. A wrong current password counts towards the lockout, and both pages share
  the sign-in's limit per address. The change ends every other sign-in of the account at once, as a password change
  does, keeps this browser's, and tells the previous address by email, naming the new one masked
  (`n•••@example.com`). The two emails are templates of their own (`Resend:Templates`: `EmailChange`,
  `EmailChangeNotice`); a new column of the player (the schema regenerated, as before the first release).
- **A forgotten password is reset by an emailed link:** "Forgot your password?" on the sign-in page asks for an address
  and answers the same whatever it is; an account gets a link to its own page of a new password (with "Suggest a
  password"), at most one email per account every half hour (`Auth:PasswordResetEmailCooldown` — the emails are a
  provider's limited budget; a link sent before keeps working meanwhile). The link lives an hour
  (`Auth:PasswordResetTokenLifetime`, a token provider of its own) and works once; a wrong one says nothing of the
  account. The new password keeps the rule and is not the current one. The reset ends every sign-in of the account at once
  — this service's own, the apps' tokens, their sessions and hub connections — lifts a lockout, leads on to the sign-in
  and tells the account by a second email. The two emails are templates of their own (`Resend:Templates`:
  `PasswordReset`, `PasswordResetNotice`); a new column of the player (the schema regenerated, as before the first
  release).
- **A player changes the password** on a page of this service, `/account/password`, signed in here (the sign-in's
  cookie, never an app's token; without it the browser is led to the sign-in and back): the current password, then a
  new one by the password rule and not the current one, with "Suggest a password". A wrong current password counts
  towards the lockout as a wrong password does at the sign-in, and the page shares the sign-in's limit per address. The
  change ends every other sign-in of the account at once — this service's own, the tokens the apps hold (revoked), and
  their sessions and hub connections (`identity-service.account-credentials-changed`) — while the browser that made it
  stays signed in.
- **A random password on the registration page:** "Suggest a password" fills the field with 20 random letters and
  digits in groups of five and shows them, so they can be kept — the page's first script, a static file of this service
  (`/account.js`); without it the button stays hidden.

### Changed

- **A success with nothing to say answers 204** (it was 200 with no body): `PUT /players/me/nickname`,
  `PUT /players/me/display-name`, `POST /admin/accounts/{id}/ban`, `/unban`, `/deactivate`, `/reactivate`, `/grant-admin`,
  `/revoke-admin`, `PATCH /admin/email-templates/{id}` and `POST /admin/email-templates/{id}/publish`.
- **The API document names every answer:** each route's success by its type and each refusal its domain may answer (404,
  409, 422, 403 …) as the platform's problem, beside those the platform gives every route; the bodies a client sends carry
  their fields' rules — a nickname's length and characters, a display name's and a ban reason's length. The account pages
  are forms of this service, not the API, and the document leaves them out. It is published where the deployment says so
  (`Diagnostics:ApiDocument`), whatever its environment's name — it was Development's alone; an error answer carries the
  exception's stack only by `Diagnostics:StackTraces`.
- **The registry is read by page down to 100 000 rows:** a deeper page (`page × pageSize`) is a 400 under `page`,
  `Validation.PageTooDeep`; a search, a filter or a sort reaches further.
- **A deployment does not start without its owner, whatever its environment's name:** the owner is required where the
  deployment's environment file is mounted — it was in Production alone; elsewhere (the local stack, the tests) the seed is
  skipped without one, as before.
- **An account's name in the account system is its id,** never changing — no longer a copy of its e-mail address: the
  sign-in finds the account by its address (unique among the accounts), and the tokens' `name` is the address, as before.
  The address, which an account now changes on its page, is kept in one place.
- **The emails' templates are the service's own setting:** their aliases (`Resend:Templates`, `appsettings.json`) are
  the same in every environment, not a deployment's — `Resend:ConfirmationTemplateId` left the environment (an
  environment that still gives it changes nothing).
- **A password is at least 16 characters and not an obvious one** (at most 100, as before; no rule of composition):
  registration refuses a shorter one, one made mostly of runs — one character repeated, a sequence of letters or digits,
  a stretch of a keyboard row, either way (`Account.PasswordObvious`) — and one that holds the nickname or the name of
  the e-mail address (`Account.PasswordHoldsName`), saying why on the page; the page tells the browser the bounds of the
  password and the nickname. The owner's seed refuses such a password too, naming `Owner:Password` and never its value —
  the start stops. A password chosen before still signs in.

### Fixed

- **Two registrations at once on one nickname or one address are answered by the page:** the one that lost the race got a
  409 in JSON instead of the registration page. A nickname is now held while a registration or a change checks it, so the
  second is told on the page that it is taken; an address taken meanwhile is answered as any taken address is — "check
  your email", its holder told.
- **An e-mail address is one account's, held by the database:** only the account system's check before a write held it,
  and two registrations at once on one address — or a registration and a change to it — could both pass it, leaving two
  accounts under the address, whose every sign-in then failed. The address's index is unique now; the second write is
  refused (409), as a nickname's race is (the schema regenerated, as before the first release).
- **An app asking for no page (`prompt=none`) without a sign-in here is told so** — `login_required` back to the app,
  as OpenID Connect says — instead of being sent to the sign-in page.

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.3.0**: the event of what an account signs in with changed (only added).
- Bumped `Platform.Shared.*` to **1.34.0**: an endpoint's answer typed and the API document naming every answer, the
  document and the stacks by the deployment's settings, a number sent in quotes refused (400 `Request.InvalidJson`), a
  registry read by page down to 100 000 rows, a client counted by its network, the cache's eviction always on; past
  1.33.1, whose request log writes only the levels `Logging:LogLevel` lets through — at the default of Information a probe
  that answers is no longer written — and whose start on an empty database logs no failed command of the migrations. The
  commit `/version` reports is read by the SDK's own Source Link: the repository's step that asked git for it is gone, and
  a test holds the stamp.

## [0.7.0] - 2026-11-29

### Changed

- **A player is its account — one id** (breaking for a client): a profile is kept under its account's id, the `sub` of
  its tokens — the one id every other service already named a player by; the profile's own id and its `userId` are
  gone. `GET /players/by-ids` takes `ids`; an avatar's images live under the player's id. The database holds a profile
  to its account and a ban to the account that gave it (foreign keys); the reads and the cache take the one id, the
  caller's own included.
- **A nickname and a display name** (breaking for a client): the unique name is the **nickname** — the @-name a player
  is known by, the rule as before (`PUT /players/me/nickname`, registration's field `nickname`, `Owner:Nickname`); the
  **display name** is new and optional — any language and spaces, at most 64 characters, kept in one Unicode form,
  no control character or direction mark, a blank one clears it (`PUT /players/me/display-name`). The picker and the
  registry find a player by either; the registry sorts by `nickname`.
- **The player and the account, apart** (breaking for a client): a player's routes stay under `/players`; the
  account's move to `/accounts` — closing one's own (`DELETE /accounts/me`) — and to `/admin/accounts` — the registry
  and the admins' and the owner's actions, deactivation among them (it was `POST /players/{id}/deactivate`).

- **What takes an account's access away ends it at once:** a closed account — by its owner or an admin — and an
  admin's rights taken publish events naming the account (`identity-service.account-deactivated`,
  `identity-service.admin-rights-revoked`), as a ban already did: the BFFs end the account's sessions and the
  notification hub its connections, instead of waiting for the next token refresh.
- **Signing out ends the sign-in here too:** the end session endpoint (`/connect/endsession`, OpenID Connect
  RP-Initiated Logout) clears this service's sign-in cookie and sends the browser back to the client's own post-logout
  address (`Clients:UserBff:PostLogoutRedirectUri`, `Clients:AdminBff:PostLogoutRedirectUri`), and to no other — "sign
  in" after "sign out" in the same browser asks for the password again. `POST /logout`, which nothing called, is gone.

### Fixed

- **A banned player is told at once:** the ban's event named the player by the profile's own id, which no connection
  of the notification hub is known by, so the push never reached the player; it names the account now.

### Security

- **The email templates are the owner's alone:** any admin could change or delete the platform's emails, the
  confirmation one among them — stop the registrations or send a phishing text from the platform's address.

### Dependencies

- Bumped `Platform.Shared.*` to **1.33.0** (an expired token refused after 30 seconds by the other services, a line per
  consumed message) and `TurnBasedGame.Contracts` to **1.2.0** (the account's events). Past 1.31.0, whose new package
  (a backend-for-frontend's) this service does not use. The tests assert an error answer — its status, its error code and its trace id — with the platform's helper
  (`ShouldBeProblemAsync`, `ShouldAllBeProblemsAsync`) in place of copies of their own and hand-written reads of the
  body: a status alone passes on a route that does not exist, and a list of answers is named whole.

## [0.6.0] - 2026-11-27

### Security

- **A request's body is bounded:** at most 64 KB on any route (the platform's default, which was Kestrel's own, about
  28.6 MB), past it a 413 as it is read. An avatar's upload takes the largest picture (512 KB) and its form — before,
  a body of any size was read whole into the form before the size was checked; an email template's create or change
  takes 256 KB of HTML. `RequestBodyLimitTests` holds which routes declare more.

### Added

- **A release page on GitHub for every version:** the main pipeline publishes it after the tag — the version's section of this changelog, both images it pushed (the service and the email provider's stub) by digest, and the changes since the version before. A version without a section here stops the run before anything is published.
- **The platform's shared checks hold every project** (`Platform.Shared.Build`, a global package reference): the .NET
  analyzers as errors, the banned APIs (the clock read directly among them), the reference checks between the layers,
  the audit of vulnerable packages. Every pull request is read by gitleaks too: secrets and the platform's text rules,
  over its commits.

### Changed

- **The probes are logged at Debug** (`Platform.Shared.*` **1.29.0**): a container's health check asks twice a minute.
- **The time is the service's clock** (`TimeProvider`): a profile's registration, a ban, its lifting, a deactivation
  and the confirmation email's cooldown are taken from the registered clock, not read by the profile — a test fixes the
  time it checks.
- **"Not found" is one answer, and it reveals nothing:** to a player, a profile that is missing, not confirmed yet or
  deactivated answers the same 404 `PlayerProfile.NotFound` on reads and commands alike — the reads answered the generic
  `General.NotFound`, and the caller's own routes `PlayerProfile.NotFoundByUserId`, which is gone; an avatar with
  nothing to show is a 404 `Avatar.NotFound`, whether the player has none or players do not see the player.
  **Breaking** for a client that read `General.NotFound` or `PlayerProfile.NotFoundByUserId` there.
- The service's own log lines — the confirmation email sent, a refresh refused, the owner seeded — name their account
  `TargetUserId`, as the account actions do: `UserId` is the request's caller, which the platform adds to every line.
- A ban reason's limit, 500 characters, is one constant for the validator and the column
  (`PlayerProfile.MaxBanReasonLength`).

### Fixed

- **A profile could be served from before its last change for up to five minutes:** a read that asked the database
  just before a change committed — a ban, a new name or avatar, the admin badge — put the old profile back into the
  cache after the change had evicted it. Both reads of a profile go through the platform's read-through, which caches
  nothing a write replaced while it read (`Platform.Shared.*` **1.30.0**); the cache policy is tested on the run's Redis.
- **An email provider that does not answer no longer holds a consumer for 100 seconds:** a call to it waits at most
  `Resend:Timeout` (10 seconds, in `appsettings.json`; the SDK's client waited 100), then the send fails as a timeout,
  logged as a provider that did not answer — not one that refused —, and the consumer retries it on its ladder. Until
  then the consumer held its inbox's transaction and a database connection.
- **An email provider that could not be reached was logged as one that refused:** a refused or broken connection wrote
  "refused" at Error on every attempt; it is a provider that did not answer, a Warning, as a timeout is — the consumer
  retries it, and the failure that is final is logged once.
- **An aborted sign-in stops reading:** the profile's reads of the sign-in page, the authorization and the refresh did
  not take the request's cancellation — the sign-in page did not even take it from the request.

### Dependencies

- Bumped `Platform.Shared.*` to **1.30.0**, past 1.29.0 and 1.28.0 (the request body limit). From 1.29.0: the caller's
  id read by the platform (`RequireUserId`), a route closed unless it says otherwise (every route of this service already
  declared its access — `RouteAccessTests` holds the open ones to the account pages and the probes, and every admin
  route to the admin or the owner policy), `xmin` and the audit columns mapped by the platform (the schema is the same —
  no migration), the bucket named by the service itself (`IdentityStorage.Bucket` — the same name). The tests take the
  fake clock of `Microsoft.Extensions.TimeProvider.Testing` **10.11.0**.
- **One .NET SDK, pinned by `global.json`** (10.0.404), locally, in CI and in the image: the runner image also carries
  a newer SDK, which `dotnet` took without the file — its analyzers differ from the ones a developer runs.

## [0.5.0] - 2026-11-21

### Added

- **Docker learns that the service is ready, not only started:** the image's health check runs the service itself with
  `--healthcheck`, which asks the running process's `/ready` on the loopback and exits 0 or 1 without starting
  (`Platform.Shared.*` **1.27.0**; the image has no shell, so the check is the service) — every 5 seconds in its first
  minute, every 30 seconds after. `docker compose up --wait` and `depends_on: service_healthy` wait for it.

### Dependencies

- Bumped `Platform.Shared.*` to **1.27.0** (the readiness probe; nothing else changes here).
- CI: the main pipeline's Docker actions move to the versions that run on Node.js 24 (`docker/setup-buildx-action@v4`,
  `docker/login-action@v4`, `docker/build-push-action@v7`); the earlier ones ran on Node.js 20, which GitHub's runners
  deprecated.

## [0.4.0] - 2026-11-20

### Added

- The service image: a two-stage `Dockerfile` — built in the .NET SDK image, run on the chiseled ASP.NET Core 10.0.15
  runtime (no shell, a non-root user), both base images pinned by digest; the package-feed token is a BuildKit secret
  that never lands in a layer.
- The main pipeline: a merge to `main` runs the gate again, pushes the image to GHCR (tags: the version and
  `sha-<commit>`) and puts the annotated tag `vX.Y.Z`, naming the image digest, on the merge commit; a version already
  tagged stops the run, so every merge to `main` carries a new version.
- **The Data Protection key ring lives in the database** — the keys behind the sign-in cookie, the anti-forgery tokens
  and the tokens of the emailed links: a table of its own, each key encrypted under the certificate of
  `DataProtection:Certificate` and `DataProtection:CertificateKey` (PEM, checked at start), the application name
  `identity-service`. A sign-in or a link one instance issued another reads, a restart loses none of them, and a copy of
  the database alone forges nothing; the ring lived in a folder of the process, lost with its container. Needs the
  regenerated `InitialCreate` (reset the local database once).
- **An avatar is kept in three sizes and read through the service** (`GET /players/{id}/avatar?size=64|128|256&v=`):
  an upload is read by its content — JPEG, PNG or WebP, whatever type the client claims — its dimensions checked from
  its header before it is decoded, and encoded anew as WebP in 64, 128 and 256 pixels, so no metadata (a photo's
  location) and nothing embedded is kept. The images live in the object storage under their version, a short hash of
  their content, which the profile names (`avatarVersion`): at that version the answer is cached by a browser for good
  (`immutable`), otherwise it is checked each time; a new avatar removes the previous one. The service creates its bucket
  at start. Needs the regenerated `InitialCreate` (reset the local database once).
- **The email provider's stub as an image** (`stubs/resend/Dockerfile`): WireMock.Net 2.30.0, the version the tests
  run in process, with the very mappings they answer by, run by an unprivileged user — for a deployment without this
  repository (the platform's compose on localhost and its CI). The main pipeline publishes it with every release of the
  service, under the service's version (`tbgp-resend-stub`), and the release's tag names its digest on a line of its
  own, beside the service's. A mapping answers by itself — a status, headers and a JSON body, never a proxy or a
  webhook — so the stub calls nowhere, which the tests check.

### Changed

- **The deployment's environment comes from an environment file** (`Platform.Shared.*` **1.25.0**):
  `/run/secrets/environment.json`, shaped like `appsettings.json` and read over it, required in Production; the local
  stack gives the same keys as environment variables. The committed `appsettings.json` holds only the service's
  behaviour and no longer carries local addresses, so a deployment without its environment does not start: a missing
  or invalid value stops the start, naming its key. The database's registration reads and checks its connection string,
  Redis is read from `ConnectionStrings:redis` only. **Breaking** for a local setup that relied on the committed
  addresses.
- **Seq is named by the environment** (`Serilog:WriteTo:Seq`: `Name`, `Args:serverUrl`) and required in Production; the
  committed settings name only the console, and the tests ship their logs nowhere.
- **One public address, `Auth:PublicAddress`:** the issuer of the tokens, whatever address a request came in by (a BFF
  in the deployment's network and a browser at the edge see one issuer), and the base of the confirmation link —
  `Resend:ConfirmationBaseUrl` is gone (**breaking** for a configuration that set it). Its scheme decides whether
  `/connect/*` takes only https: an https address requires it, plain http is allowed only for a local address, and
  anything else stops the start; the requirement used to be lifted everywhere, production included. Behind an edge
  proxy that takes TLS off, the proxy must be trusted in `ForwardedHeaders`.
- **The BFFs' clients come from the settings** (`Clients:UserBff`, `Clients:AdminBff`: `RedirectUri`, `ClientSecret`,
  checked at start): the seeder creates a missing client and brings an existing one up to the settings at every start,
  so a new return address or secret is a change of the environment and a restart, never an edit of the database. Both
  were in code.
- **The keys of the tokens come from the settings** (`Auth:Keys:Signing`, `Auth:Keys:Encryption`: RSA private keys in
  PEM, checked at start): the same in every instance and across restarts, so the codes and refresh tokens one instance
  issued another reads and the key set the services fetched stays valid; a key's id is its RFC 7638 thumbprint.
  OpenIddict's development certificates are gone.
- **Every email goes through Resend's API at the address of the settings** (`Resend:ApiUrl`): Resend in production, its
  stub everywhere else — WireMock mappings in `stubs/resend`, which the tests run in process and the local stack as a
  container, with a pinned copy of Resend's OpenAPI document the stub's answers and the service's requests are checked
  against. The development sender that wrote emails to a folder (`DevEmail:OutputPath`) and the choice by the
  environment's name are gone — **breaking** for a local setup that read the emails from that folder.
- **The email provider's settings are checked at start** (`Resend:ApiUrl` — https, or plain http only when local;
  `ApiKey`; `SenderEmail`; `ConfirmationTemplateId`): a missing or invalid value stops the start, naming its key — an
  empty key surfaced only at the first email, and the SDK then silently took the `RESEND_API_KEY` variable instead.
- **The account pages carry the platform's brand from the settings** (`Branding:Name`, checked at start): in every
  page's title and above its heading — the code and the image carry no brand.
- **Creating or changing an email template needs its `variables`** (an empty list for none), else a 400 under
  `variables` — **breaking** for a client that left them out: the SDK sent a null the provider's contract does not
  allow, and an empty list in a change would have cleared the template's variables.
- **An avatar is at most 512 KB and 1024×1024 pixels** (it was 2 MB): the player app crops and shrinks a picture before
  it sends it. The profile names the avatar's version (`avatarVersion`) instead of its object key (`avatarObjectKey`),
  and an upload answers `{ avatarVersion }` — **breaking** for a client that read the key.
- **The object storage's region is required** (`ObjectStorage:Region`, `Platform.Shared.*` **1.26.0**): requests are
  signed for the region the storage is configured with.

### Fixed

- **A failed call to the email provider answered 500:** the SDK throws on a failure by default, so the template routes'
  404, 422 and 502 never happened (the tests replaced the SDK with a substitute that did not throw), and a failed
  confirmation email surfaced as the SDK's own exception. The SDK now reports a failure in its response, which the
  routes and the sender read.
- **An avatar could never be uploaded:** nothing created its bucket (the local stack's setting for it is not one its
  storage reads), and no test reached the storage. The service now creates its bucket at start, and the tests run on a
  real one. The object key no longer takes the client's file name.
- **The tests read the email stub's journal through values it may leave out** (CS8602 ×8): a missing request or answer
  would have surfaced as a null deep in an assertion. The stub hands out its journal as exchanges — a request and its
  answer, both required — and an incomplete entry stops the test at once.

### Security

- **Each package is restored from one source only** (`packageSourceMapping` in `nuget.config`): `Platform.Shared.*`
  from the platform's feed, `TurnBasedGame.*` from the product's, everything else from nuget.org — the image's build
  too. NuGet took a package from whichever source answered first, so the same id and version published on nuget.org
  could have reached a build (the warning NU1507 said so).

### Dependencies

- Pinned the transitive `Humanizer` of the tests to **3.0.10**: WireMock's templating takes it at 2.14.1 or later, and
  its lowest, 2.14.1, brings language packs that require `Humanizer.Core` 2.14.1 exactly, while `JsonSchema.Net` requires
  `Humanizer.Core` 3.0.10 — the core and its language packs did not match (NU1608 ×48).
- Pinned the transitive `Microsoft.AspNetCore.WebUtilities`, pulled by `Resend`, to **10.0.15** (GHSA-x33c-w48q-qrgc, CVE-2026-114149: multipart form processing could bypass the header-count limit — a denial of service). The latest `Resend` still allows 10.0.12, so updating it would not help.
- Moved the .NET packages to the security servicing release **10.0.15** (from 10.0.13), the pinned `System.Security.Cryptography.Pkcs` and `.Xml` and the local `dotnet-ef` tool with them.
- Bumped `Platform.Shared.*` to **1.23.1** (its own .NET packages on 10.0.15; nothing changes here), then **1.25.0**
  (the environment file, https by the address's scheme, Seq required in Production — above).
- Added `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` **10.0.15** (the key ring in the database).
- Bumped `Platform.Shared.*` to **1.26.0** (the object storage: the service's bucket made at start, objects read with
  their type, the region). Added `SkiaSharp` **4.157.0** with its native part for Linux without system dependencies
  (the avatars' images; it loads in the chiseled runtime image).
- Tests: added `WireMock.Net` **2.30.0** (the email provider's stub), `JsonSchema.Net` **9.7.0** and
  `JsonSchema.Net.OpenApi` **5.1.0** (its check against the provider's OpenAPI document); removed `NSubstitute`.

## [0.3.0] - 2026-11-09

### Added

- **Registration and email confirmation are pages of this service**, like the sign-in page, so a password never passes through an app: `GET/POST /register`, `GET /register/sent` ("check your email"), and the link in the email now opens `GET /confirm-email` here, which confirms and leads on to sign-in (opening it again, or a mail scanner opening it first, is harmless). The return address of the sign-in flow is carried through registration and the email. `Resend:ConfirmationBaseUrl` is now this service's public address (locally `http://localhost:5100`) — **update a local `appsettings.Development.json`** that still points it at the player BFF.
- **Sending the confirmation email again** (`POST /resend-confirmation`, a form on the "check your email" and the failed-link pages): a fresh link, and the earlier ones stop working. The answer is the same whatever the address, and an unknown, confirmed, banned or deactivated account gets nothing. At most one email per account per `Auth:ConfirmationEmailCooldown` (1 minute; registration starts it). The link's lifetime is `Auth:EmailConfirmationTokenLifetime` (1 day). Needs the regenerated `InitialCreate` (reset the local database once).
- **Guards against guessing passwords and flooding:** an account locks after `Auth:Lockout:MaxFailedAttempts` wrong passwords in a row (5) for `Auth:Lockout:Duration` (5 minutes) — answered exactly as a wrong password, and a successful sign-in resets the count; attempts per client address are limited — signing in to `Auth:SignInLimit` (10 a minute), registering and asking for the confirmation email again together to `Auth:RegistrationLimit` (5 per 15 minutes) — a refused attempt is a 429 with `Retry-After` and a page saying when to try again; an unknown address costs a password hash like a known one, so the answer time does not tell them apart. Behind a reverse proxy the client address is the proxy's until forwarded headers are configured (a deployment setting).
- **The admin badge:** player profiles (`/players/{id}`, `/players/by-ids`, `/players/me`) carry `isAdmin` — whether the player held the admin role at their last sign-in — so the player app can mark admins in chats and games (its own token never says so). The sign-in flow keeps it up to date; a removed role clears it at the next sign-in. Needs the regenerated `InitialCreate` (reset the local database once).

- **The admin registry searches and filters players** (`GET /admin/players`): `q` — a part of the name or of the e-mail; `status` — `Active`, `Banned` or `Deactivated`, as the rows name it (a deactivation outranks a ban); `sort` — `registeredAt` or `displayName`, a minus for descending, newest first by default (it listed the oldest first). Deactivated players are listed too — they were hidden, so an admin could not find whom to reactivate. Each row carries the account's e-mail, its `status`, the ban (`banReason`, `bannedByAdminId`, `bannedAtUtc`) and `deactivatedAtUtc`. Needs the regenerated `InitialCreate` (reset the local database once): the `pg_trgm` extension and the indexes of the player lists.

- **A player picker for finding other players** (`GET /players`): a feed of players to invite, ordered by name, paged by cursor (`limit`, `before`/`after`, for infinite scroll) and filtered by `q` (a part of the name, trigram). Banned and deactivated players are not listed, nor accounts that never confirmed their e-mail (anyone could otherwise register names every player sees), and a row is the public profile (no moderation details). Served by the player-list indexes already in place — no new migration.

- **The owner and the admins.** Two roles, `Admin` and `Owner`; admin rights are either of them (the `platform.admin` scope through the admin app, the `isAdmin` badge). The platform's one owner is seeded at startup from the `Owner` section (`Email`, `Password`, `DisplayName`): a confirmed account with the owner role and a profile, created only while no account holds the role and never changed afterwards (the password is a first one, for the owner to change). In Production the service does not start without an owner or the section; elsewhere the seed is skipped. An address that already belongs to an account stops the start — an account someone registered is never promoted.
- **Only the owner makes and unmakes admins:** `POST /admin/players/{id}/grant-admin` and `POST /admin/players/{id}/revoke-admin` — the caller needs `platform.admin` and the owner role, which is read from this service's database on each call. A banned or deactivated player cannot be made an admin (409 `Roles.NotEligible`), and the owner's own rights do not change (409 `Roles.OwnerFixed`). The target's badge changes at once; a revoked admin's next refresh is refused (`invalid_grant`).
- **Admins cannot act against admins:** banning or deactivating an admin or the owner through the admin routes is refused (403 `Roles.Protected`) — the owner revokes the role first; the owner cannot deactivate their own account (409 `Roles.OwnerCannotDeactivate`).
- **Token entries are pruned:** every hour OpenIddict's own Quartz job (`OpenIddict.Quartz`) removes the token and authorization entries that are expired, revoked or redeemed and older than 14 days — the tables only grew. It runs on the platform scheduler (`Platform.Shared.*` **1.16.0**: its store in this service's database — Quartz creates its `qrtz_` tables the first time — one instance of the service running it, `Scheduler:Name` = `identity-service`), and reads only the old entries, by an index on their creation date. Needs the regenerated `InitialCreate` (reset the local database once).
- **The admin registry tells a pending account apart:** `status` `Pending` — registered, its e-mail not confirmed yet (a ban or a deactivation outranks it) — and `Active` now means seen by other players; filter by either.

### Changed

- **The JSON `POST /register` and `POST /confirm-email` are gone** (no client may send a password or confirm outside the pages) — **breaking** for a caller of either.
- **A refused sign-in answers the sign-in page again** (400) and says why — an unconfirmed email (with a link to send it again), a ban, a deactivation, or else the generic "Invalid email or password." — instead of redirecting to `/login?error=invalid`. A sign-in without a return address to follow lands on the player app (`Auth:DefaultReturnUrl`, checked at startup).
- **Scopes are granted per client and per account:** granted = requested ∩ allowed for the client ∩ allowed for the account. The player app (`user-bff`) is never granted `platform.admin`, even for an admin; a non-admin signing in through the admin app (`admin-bff`) is refused at the authorization endpoint (`access_denied`) instead of being signed in without rights. Role names are constants.

- **Explicit nulls on every channel** (`Platform.Shared.*` **1.10.0**): HTTP responses, bus messages and the profile cache write a null property as `"field": null` instead of omitting it (0.2.1 below still omitted nulls), so every field of a contract is always present. Readers are unaffected.
- **One error contract for the frontend** (`Platform.Shared.*` **1.11.0**): a validation error is a list of `{ field, code, message, params }` under the request's own field names (camelCase, as the client sent them) with stable codes (`Validation.NotEmpty`, `Validation.Email`, …) — **breaking for a client that parsed the old `errors` dictionary**. A request that cannot be bound (malformed JSON, a value of the wrong type) is a 400 naming the field, in every environment, and every error status answers with a problem body carrying `errorCode` + `traceId`, including an authentication challenge (401), a forbidden call (403) and an unknown route (404).
- **The platform request pipeline:** request validation runs in the shared `ValidationBehavior` (the local copy is gone), and the error middleware runs first, so a failure in authentication or antiforgery answers with a problem body, not an empty 500.
- **Consumer retries, configured** (`Messaging:Retry`: 1 s, 5 s, 15 s): the confirmation-email consumer retries a transient provider failure instead of moving the message to `_error` at once, consumes through the transactional inbox (a redelivered message is handled once), and logs under the trace of the request that registered the player.
- **Redis is only a cache** (`Platform.Shared.*` **1.14.0**): while Redis is down the profile reads go to the database, and `/ready` reports Redis `degraded` with the service still ready. `/ready` also reports the outbox (`degraded` once an event has waited longer than `Messaging:Outbox:MaxAge`, 1 minute).
- **The database schema is named in snake_case** — every table, column, key and index, the ASP.NET Identity and OpenIddict tables included (`asp_net_users`, `open_iddict_tokens`, …). Needs the regenerated `InitialCreate` (reset the local database once).
- **The public profile no longer tells why or when a player was banned:** `banReason` and `bannedAtUtc` are gone from `/players/{id}`, `/players/by-ids` and `/players/me` (`isBanned` stays) — that is moderation data, for the admin registry. **Breaking** for a client that read them.
- **The client's address behind a proxy** is read from `X-Forwarded-For` only when the request comes from a proxy listed in `ForwardedHeaders:KnownProxies` / `ForwardedHeaders:KnownNetworks` (none by default — the header is ignored), so the attempt limits and the logs see the player, not the proxy.
- **Access tokens live 5 minutes** (`Auth:AccessTokenLifetime`; it was OpenIddict's default of an hour): the services trust the token until it expires, so a ban or a revoked admin role now reaches them within minutes. The BFFs refresh it before it expires.
- **A search needs at least three characters** (`Platform.Shared.*` **1.16.0**): `q` in `GET /players` and `GET /admin/players` of one or two characters is a 400 under `q` — **breaking** for a client that searched by two (such a search read the whole trigram index).
- **The log levels come from `Logging:LogLevel` only** (`Platform.Shared.*` **1.16.0**): `Serilog:MinimumLevel` is gone from the settings; the end of a command is logged at Information, of a query at Debug, and a request slower than 500 ms as a Warning.
- **No e-mail address in the logs:** the service's log lines name an account by its id — the confirmation email by the account and by the provider's id of the email, the seeded owner by the account; a failed owner seed, a failed send and the `Account.EmailAlreadyExists` error no longer carry the address in their text. The development email sender logs only its folder (no file name, no link — the link holds a token). Every log line is a source-generated method (`[LoggerMessage]`).
- **The service does not start without its broker and object storage settings** (`Platform.Shared.*` **1.17.0**): `RabbitMQ:Host` is required (no silent fallback to `localhost`), and so is the `ObjectStorage` section (an absolute address and both keys) — a missing or invalid value stops the start with the key's name, instead of failing at the first avatar upload.
- **For players, an account whose e-mail is not confirmed does not exist:** `/players/{id}` answers 404 for it, as for an unknown id, and `/players/by-ids` leaves it out; it appears as soon as the e-mail is confirmed (confirming activates the profile in the same transaction). The admin routes work with every account, and each row of the admin registry carries `emailConfirmed`. The picker reads partial indexes holding only the players it shows, so accounts nobody sees never slow it down. Needs the regenerated `InitialCreate` (reset the local database once).
- **A display name is 3 to 50 Latin letters, digits, `_`, `-` and `.`, and one account's whatever its case** — a mixed alphabet passes for another player (an "admin" whose "a" is Cyrillic), and so did "Alice" beside "alice"; a shorter name could not be found by a search (it starts at three characters). Another character is a 400 `PlayerProfile.DisplayNameInvalid` under `displayName`, a shorter name a 400 `Validation.MinimumLength` (the registration page says so), a name another account holds in any case a 409 `PlayerProfile.DisplayNameTaken` (the page too); a player may change the case of their own. **Breaking** for a client that sent other characters or a shorter name. The lists order names whatever their case, the same on every server.
- **The service starts only on the platform's database** (`Platform.Shared.*` **1.18.0**): UTF-8, collated by PostgreSQL's built-in `C.UTF-8` provider (PostgreSQL 17+) — otherwise it stops before its migrations, naming what differs. **Reset the local database's volume** (a cluster created with the image's default is collated by libc); the local stack creates it so (the platform host).
- **An enum in a query is read by its name only** (`Platform.Shared.*` **1.20.0**): a `status` in `GET /admin/players` spelled otherwise than the rows spell it, or a number, is a 400 `Request.InvalidValue` under `status`, after authorization (another spelling named no field, and a number passed) — **breaking** for a client that sent a number.
- **The account actions are logged with their target:** a ban, its lifting, a deactivation (by an admin or by the player), a reactivation, and the admin role granted or taken each write one Information line naming the player's profile and account (`PlayerId`, `TargetUserId`); who acted is the request's `UserId`, on every line. The ban reason — an admin's free text, kept on the profile and shown in the admin registry — is never logged.

### Fixed

- **Open redirect after sign-in:** `/login?returnUrl=https://evil.example` sent the browser anywhere after our own sign-in page. A return address is now followed only when it is a local path (not `//host`, `/\host` or one with a control character); the authorization endpoint passes its own address as one.
- **Reflected XSS on the sign-in page:** the return address was written into the form unencoded. The pages are now Razor components, which encode every value they write.
- **The confirmation link led nowhere:** it pointed at the player BFF, which has no such route (and `/confirm-email` here was a JSON POST).
- **An admin signing in through the player app got an admin token:** the scope was granted by role alone, whatever the client asked for.
- **A banned or deactivated account's refresh was refused with `access_denied`** — not a token-endpoint error (RFC 6749 §5.2), so a BFF read it as "Identity Service unavailable" and kept the session alive with every call failing. It is now `invalid_grant`, on which the BFF ends the session.
- **A removed admin role kept its rights until the refresh token expired** (14 days): a refresh now refuses (`invalid_grant`) a session whose scopes the account may no longer hold.

- **`POST /logout` lost its redirect:** the handler was bound as a `RequestDelegate`, which discards the returned result, so logout cleared the login cookie but answered an empty 200. It now redirects to `/login`.
- **Avatar upload:** a missing file came back in the old error shape, and a request that was not a form crashed with a 500. Every avatar problem (missing, wrong type, too large) is now a validation error under the `file` field, and a non-form request is a 415.
- **Email-template admin endpoints** answered every provider failure as a 400 carrying the provider's own message (which can describe an API-key problem). An unknown template is now a 404 `EmailTemplate.NotFound`, a template the provider rejects a 422 `EmailTemplate.Rejected` with its reason, and any other failure a 502 `General.UpstreamFailure` naming only `email-provider`.
- **A database or Redis that was temporarily unreachable answered 500** (`General.Internal`); it now answers `503 General.ServiceUnavailable` with `Retry-After`. A request the client aborted is no longer logged as an error.
- **`/admin/players?page=0` answered 500** (a negative offset reached the database), and a page size had no bound; a bad `page`, `pageSize`, `sort` or `q` is now a 400 under its field.
- **Two registrations of one address at once answered 500** for the second (the unique index refused it); it is now `409 General.Conflict` (`Platform.Shared.*` **1.16.0**).
- **`/players/by-ids` resolved any number of ids** in one query; it now takes at most 100 — more is a 400 `Validation.LessThanOrEqual` under `userIds`.
- **A registration could leave an account without its profile:** the account was saved on its own, before the profile and the confirmation email, and stayed if the rest failed (the address then taken for good). The whole command is now one transaction.
- **`/ready` answered 500 and checked nothing** (the health check service was never registered). It now checks the service's own dependencies — the database, Redis and the bus (`Platform.Shared.*` **1.13.0**): a failing database or Redis makes the service unready (503), a broker outage is reported `degraded` while the service stays ready (events wait in the outbox). `/health` still checks nothing.

### Dependencies

- Bumped `Platform.Shared.*` to **1.10.0**, then **1.11.0**, then **1.13.0**, then **1.14.0**, then **1.15.0**, then **1.17.0**, then **1.17.1**, then **1.18.0**, then **1.18.1** (the migration lock is released on the connection it was taken on — a later start no longer waits for a lock left behind), then **1.19.0**, then **1.20.0**, then **1.21.0** (a rejection is logged without a stack), then **1.22.0** (a test helper of the BFFs, nothing changes here), then **1.23.0** (the tests' containers, host and schema check now come from `Platform.Shared.Testing`, which also brings the container packages); the integration tests use the new `Platform.Shared.Testing` (quiet test host, the unreachable test broker, the platform's PostgreSQL 18.3 and Redis 8.6 — the versions the local stack runs; they ran on PostgreSQL 16 and Redis 7) and set the object storage the service now requires at start; they read the business log lines with `Microsoft.Extensions.Diagnostics.Testing` **10.11.0**.
- CI: the format gate also runs the analyzers.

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
