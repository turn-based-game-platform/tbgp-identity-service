# Resend stub

The email provider's stub: [WireMock](https://wiremock.org/dotnet/) mappings that answer as Resend's API does. The
service's integration tests run WireMock.Net in process on `mappings/`; the local stack runs a WireMock.Net container
on the same folder and points `Resend:ApiUrl` at it. Production talks to Resend itself.

- `mappings/` — one mapping per file, named by its title: a success is titled with the operation it answers (the
  `operationId` of the contract — `emails/send`, `templates/get`, …), an error with `error: <name>`.
- `contract/resend.json` — a pinned copy of Resend's published OpenAPI document
  ([resend/resend-openapi](https://github.com/resend/resend-openapi), commit `5d334a6f2d291de950d778330a8fb2aa23e5d5f5`,
  API version 1.5.1), under its own licence (`contract/LICENSE`, MIT). The tests check every success of the stub and
  every request of the service against it; the document describes no errors, so an error is checked against the error
  shape Resend documents (`statusCode`, `name`, `message`). Update the copy with the SDK, from a pinned commit.
- `Dockerfile` — the stub as an image, the mappings inside, for a deployment without this repository (the platform's
  compose and its CI). The service's main pipeline publishes it with every release of the service, under the service's
  version (`tbgp-resend-stub`), and the release's tag names its digest beside the service's.

## Agreed values

| Value | The stub answers |
|---|---|
| the key `stub-resend-api-key` | accepted; no key — 401 `missing_api_key`; another key — 401 on sending, 400 elsewhere (`validation_error`) |
| the recipient `refused@stub.invalid` | 403 `validation_error` |
| the recipient `slow@stub.invalid` | accepted after five seconds — a provider that does not answer in time |
| the template `missing-template` | 404 `not_found` |
| the template `rejected-template` (change, publish) | 422 `invalid_parameter` |
| the template `provider-failure` | 500 `application_error` |

Any other template id or alias reads, changes, publishes and removes as one published template.
