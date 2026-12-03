# Response envelope implementation

## Overview

Every JSON response of the `api.` host has the same envelope. Routes build it explicitly through the helper `Api`, and the
OpenAPI document describes the same shape, so the generated contract and the runtime response cannot drift apart as long
as the rules below are kept.

This page describes the implementation and the rules developers must preserve when adding or modifying API routes.

Clients read the wire format in the generated API reference (Scalar, `/docs/api`), whose introduction is
[`ApiOverview.md`](../../Basil.Host.Rest/Http/ApiOverview.md).

## Why

A client that talks to many routes should parse one shape, whether the call succeeded, was refused or failed. Making the
route author choose the envelope helper (instead of wrapping after the fact) keeps the status code, the message and the
machine-readable error next to the code that decides them, and keeps a streamed or binary response out of any
rewriting.

## How the response is built

```text
API route
    │
    ├── Api.Ok / Created / Done / Paged ───────► Envelope<T>   (success)
    │
    ├── Api.Error / NotFound / Invalid /
    │   Unauthorized / result.Refusal() ───────► Envelope<object> with errors.code   (failure)
    │
    ├── file or image response ────────────────► unchanged
    │
    └── SSE stream ────────────────────────────► unchanged
```

`Envelope<T>` is `{ success, code, message, data, meta, errors, timestamp }`:

* `success` is `true` below status 400 and `code` repeats the HTTP status.
* `meta` is `{ offset, limit, hasNext }` for a page (`Api.Paged`) and `null` otherwise.
* `errors` is `{ code }` for a failure: `code` is a stable camelCase string.
* JSON is camelCase and enums are camelCase strings (`ApiJson.Options`).

Outcomes of the Application objects reach the client through `OutcomeErrors` (in `Basil.Host.Shared`), which maps each
outcome to an error kind and therefore to a status; `result.Refusal()` and `result.Answer()` turn an outcome
into an envelope result. A new member of an outcome enum needs a row in that mapping. The mapping should be pinned by a test that covers every
member; no such test exists yet.

### Response rules

| Response            | Envelope |
|---------------------|----------|
| JSON `200` / `201`  | Yes      |
| JSON error response | Yes      |
| File or image       | No       |
| SSE stream          | No       |
| `204 No Content`    | Not used |

A route that produces JSON returns one of the `Api` results. It does not write JSON of its own.

### Paths that never reach a route

The pipeline of the `api.` host keeps the envelope contract for requests that no handler answers:

* **A request that matches no route** (404, or a 405 method mismatch) is answered by the fallback with an enveloped
  `404`.
* **An unhandled exception** is caught by `RestPipeline`, which logs it and answers an enveloped `500` with the code
  `internalError`, provided the response has not started. A cancelled request is not an error and is not mapped.
* **The server is stopping:** `RestPipeline` answers an enveloped `503` (`shuttingDown`) with a `Retry-After`.
* **A request over a rate limit** is answered with an enveloped `429` and a `Retry-After`.

Only the `api.` host has an envelope contract; the other hosts keep their own response forms.

## API reference (Scalar)

Clients read the HTTP API only in the reference Basil serves with Scalar at `/docs/api`. Scalar renders the OpenAPI
document that `Microsoft.AspNetCore.OpenApi` generates from the route metadata; `OpenApiSetup` shapes it and adds the
Scalar transformers and options. Nothing is written by hand outside the code, so the reference changes with the code.

* **Introduction.** [`ApiOverview.md`](../../Basil.Host.Rest/Http/ApiOverview.md) is embedded in the assembly and becomes
  the document's description: sign-in, envelope, statuses, values, paging and streams.
* **Groups and badges.** `ApiTags` gives each tag its description and parent group (OpenAPI 3.2 nested tags). Stream
  routes get the Scalar badge `Stream`, routes without a token `Public`.
* **Success answer.** `Returns<T>` / `ReturnsList<T>` describe `data` (a list adds `meta`), `ReturnsFile` a download with
  its media types, `Redirects` a 307 with `Location`, `.Sse()` with `Emits` a stream and its events. A route with none of
  them returns `data: null`; a `202` answer always does.
* **Body.** `Takes<T>` (required JSON body, required fields as the server reads them), `TakesOptional<T>`,
  `TakesForm(...)` for a multipart form.
* **Errors.** Every error answer comes from the same table the runtime uses:
  * `Refuses(outcome, ...)` lists the outcome values the route can answer with; `OutcomeErrors` and `OutcomeTexts`
    give each one its status, code and text, and `Denied` is the 403 `privilegeDenied`.
  * `Fails(RestErrors.X, ...)` lists the refusals the host makes itself; the handler answers them with
    `Api.Error(RestErrors.X)`, never with a literal text.
  * `Throws<TException>()` lists the business errors the rules raise, mapped by `BusinessErrors`.
  * 401 (token routes), the paging 422 (routes with `offset`/`limit`), the body 400/422, 429, 500 and 503 are added
    from the route's shape.

  Each status becomes one response that lists its codes with their texts, narrows `errors.code` to them and carries a
  full example envelope per code.
* **Descriptions.** XML documentation on views and requests (in `Basil.Host.Shared`, the settings in
  `Basil.Application.Shared`) and `<param>` on handlers (which must be `internal`, not `private`) or `[Description]` on
  lambda parameters reach the reference. `.WithSummary` and `.WithDescription` document the public contract (see
  `AGENTS.md`, Rule 5) and do not repeat what the structure already shows.

### Runtime/reference invariant

The following must remain true:

```text
Runtime answer:  Envelope<T> built by Api, refusals from OutcomeErrors / RestErrors / BusinessErrors
Reference:       SuccessEnvelope / ErrorEnvelope from EnvelopeSchemas, errors from the same tables
```

If the envelope changes, `Api` and `EnvelopeSchemas` change in the same commit. A new refusal a route can answer is
declared on the route in the same commit as the code that answers it.

## Embedded references

API response models embed small references to the resources they mention instead of exposing only foreign-key
identifiers. A user is embedded as `UserRef` (`id` and `name`); a response must not introduce a second representation of
a user reference for the same purpose. A beatmapset and its difficulties are shown as `SetView` and `BeatmapView`.

References are resolved from the in-memory state of the objects and registries that own them, which is the source of
truth of a running server, so a response builder does not issue a database query per embedded reference. See
[`database.md`](database.md) and `docs/for-agents/persistence.md` for the storage model (awaited persistence with cache-aside reads).

## No `204` JSON responses

Basil does not use `204 No Content` for JSON API operations covered by the envelope convention.

A successful operation that has no meaningful payload answers `Api.Done(...)`:

```json
{
	...
	"data": null,
	...
}
```

rather than introducing a second bodyless-response convention.

This keeps the rule simple:

> Every JSON-producing route of the `api.` host uses the envelope.

File responses and SSE are the explicit transport-level exceptions.

## Adding or modifying an API route

When adding a normal JSON endpoint:

1. Define the response model (a view in `Basil.Host.Shared` when the console also shows it).
2. Register the route in the appropriate route group, with `.RequireToken()` when it needs a signed-in user.
3. Take the actor from the connection of the request and work through a scope (`x.ScopeTo(connection)`); the route
   holds no privilege rule of its own.
4. Return an `Api` result: `Ok`, `Created`, `Done` or `Paged` for success, and `result.Refusal()` / `result.Answer()` for
   an outcome.
5. Declare what the route answers: `Returns`/`ReturnsList`/`ReturnsFile`/`Redirects`, `Takes`, and every refusal with
   `Refuses`, `Fails` and `Throws` (see [API reference](#api-reference-scalar)).
6. Document parameters and view properties, and write `.WithSummary` and `.WithDescription` as public contract only.
7. Add explicit handling only if the endpoint intentionally produces a file or an SSE stream.

Do not wrap a result in an `Envelope<T>` by hand and do not add endpoint-specific envelope middleware.

## Common pitfalls

### Writing JSON by hand

A route that writes its own JSON bytes (or returns `Results.Json` with a different shape) breaks the envelope contract
and is invisible to the OpenAPI transformer. Use `Api`.

### Adding an SSE endpoint that negotiates its answer

A streaming endpoint is a route of its own, marked with `.Sse()`, and does not negotiate between JSON and SSE with
the `Accept` header. A failure that happens before the stream starts is still a normal enveloped JSON response. See
[`sse.md`](sse.md).

### Returning `204` for an enveloped JSON operation

Use an enveloped `200` response with `data: null` (`Api.Done`) instead.

### Forgetting the outcome mapping

A new member of an outcome enum that has no entry in `OutcomeErrors` is answered with the default error kind of its
enum, which is rarely the status the member means. Add the mapping and a test for it.

## Related code

* [`Api.cs`](../../Basil.Host.Rest/Http/Api.cs): the envelope and the helpers that build every result
* [`RestPipeline.cs`](../../Basil.Host.Rest/Http/RestPipeline.cs): exceptions, shutdown and rate limits as envelopes
* [`OpenApiSetup.cs`](../../Basil.Host.Rest/Http/OpenApiSetup.cs): the reference: transformers and Scalar options
* [`RouteDocumentation.cs`](../../Basil.Host.Rest/Http/RouteDocumentation.cs), [`RestErrors.cs`](../../Basil.Host.Rest/Http/RestErrors.cs), [`OpenApiErrors.cs`](../../Basil.Host.Rest/Http/OpenApiErrors.cs), [`EnvelopeSchemas.cs`](../../Basil.Host.Rest/Http/EnvelopeSchemas.cs): route declarations, host refusals, error responses, envelope schemas
* [`ApiOverview.md`](../../Basil.Host.Rest/Http/ApiOverview.md): the introduction of the reference
* [`OutcomeErrors.cs`](../../Basil.Host.Shared/Errors/OutcomeErrors.cs): outcome to error kind and status
* [`UserViews.cs`](../../Basil.Host.Shared/Views/UserViews.cs), [`BeatmapViews.cs`](../../Basil.Host.Shared/Views/BeatmapViews.cs): the embedded references

## See also

* [`overview.md`](../for-client/api/overview.md): where clients find the reference
* [`sse.md`](sse.md): live stream behavior
* [`database.md`](database.md): persistent data and repository structure
* [`beatmap-ingestion.md`](beatmap-ingestion.md): beatmap identity and ingestion
