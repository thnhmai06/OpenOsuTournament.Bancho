# Gateway

## Overview

The gateway is the admission control of Basil: for every request that wants to enter the system it answers `Allow` or
`Deny`, using only facts that exist before any business logic runs. A request that is too frequent, too concurrent
or arriving while the server is overloaded never reaches a module.

The rate limiter (`System.Threading.RateLimiting`, one registration), the login-attempt guard and `Admission` live in
`Basil.Gateway`, with the load policies below (bulkhead, shedding, health). The Rest, Stable and IRC hosts call `Admit`
before they handle a request and `Release` when it ends, handing over the `Session` of the caller (or the token of an osu!
client); the gateway reads the session and picks the allowance, so no host holds an admission rule.
`RuntimeSampler` reports the load to the gateway at every sample. The size of an upload is not a gateway decision: nginx
refuses a declared length above the route's ceiling, and the hosts read the body as a guarded stream (see
[`edge.md`](edge.md)).

## Why

Limits written inside each host are repeated, drift apart and are easy to forget on a new route. Putting them in one
place makes the policy visible, testable and the same for every protocol. The gateway is kept apart from the business on
purpose: a ban or a restriction is a business fact, decided at login and by capabilities (see
[`../for-agents/identity-privileges.md`](../for-agents/identity-privileges.md)); the gateway only protects the process.

## What

* **A guard.** `Basil.Gateway` references the rate-limiting library of the platform and, to protect per object (a user,
  a session, a room), the Application services and capabilities it guards with (owner decision 2026-11-25). The hosts
  reference it. It never processes a request: it lets it in or keeps it out.
* **Allow or Deny only.** A decision carries a reason code and, when useful, a retry delay. It does not translate, route or
  dispatch.
* **The host enforces.** The host reports a denial in its own protocol. On Rest and on the web and game endpoints of
  Stable a denial is HTTP 429 when the subject is over its allowance and 503 when the server is shedding or the kind of
  work is full, both with `Retry-After`; Rest answers in the response envelope (`rateLimited` or `busy`). `/health` is
  never refused. On IRC a line over the allowance is answered with a `NOTICE` and the connection is closed; a line refused
  for load gets a `NOTICE` and is dropped. A signed-in caller is counted as a user, whatever the number of its connections.
  A request without a user (a picture, the sign-in form, `/health`, the docs) meets only the server's capacity for its kind
  of work; the reverse proxy holds every per-address limit (connections, requests, sign-in forms).
* **No admission facts from the business.** There is no interface through which the gateway asks the business whether a user
  is banned or restricted; the one thing it reads is the effective privileges of the user, which pick the counts of the allowances.

### Policies

| Policy | Limits | Keyed by |
|---|---|---|
| Rate | requests or attempts per window | the signed-in user, or the account for sign-in attempts |
| Concurrency | requests in flight | the kind of work (a bulkhead), the user |
| Load | refuse or shed work while the server is overloaded | the priority of the work |

### One subject: the signed-in user

The host hands the `Session` of the caller to the gateway, which turns it into a subject (a user key, a session key and
the effective privileges of the account) it keeps to itself. All of a user's connections share one key. For the osu! client the
host hands over the `osu-token` and the gateway resolves the session itself.

There are six per-user allowances. An entry point does not pick one: it declares its kind of work (`WorkClass`), and the
kind decides the allowance. A request is counted once, against one allowance.

| Allowance | Counts | Player | `Tournament` | Kind of work |
|---|---|---|---|---|
| Poll | the bancho poll of an open osu! client, per **session** | 1 200 per minute | same as everyone | `Poll` |
| Actions | gameplay, rooms, accounts and every change through the HTTP API | 120 per minute | 480 per minute | `Interactive` |
| Reads | listings, searches, leaderboards (`getscores`) | 300 per minute | 1 200 per minute | `Listing`, `Scores` |
| Chat | chat messages, `!mp` commands included | 10 per 5 s | 40 per 5 s | the rule `Chat` |
| Uploads | uploads; one at a time; the declared bytes of each | 30 per minute, 1 GiB per hour | 120 per minute, 4 GiB per hour | `Upload` |
| Streams | live streams opened, and open at once (spectate streams included) | 60 per minute, 20 open | 240 per minute, 80 open | `Live` |

* **Counts are set per privilege, windows once.** Each allowance but the poll has one window for everybody
  (`rateLimits.windows`); each privilege sets only counts (`rateLimits.allowances.<privilege>`: `player`, `supporter`,
  `moderator`, `developer`, `tournament`, `owner`). The Player has every count. For another privilege a count may be left
  empty, and then it is the Player's. A count of 0 or less is unlimited: that allowance is not charged (the server's
  concurrency caps and load threshold still apply). By default `Tournament` has four times the Player's counts,
  `Moderator`, `Developer` and `Owner` 240 actions and 600 reads, and `Supporter` has none of its own.
* **The highest count wins.** An account's count for an allowance is the highest among the privileges in its effective
  privileges, and unlimited beats any number. The privileges are read at each request; no entry point is marked.
* **The poll is per session.** One open client polls many times a second and a user may run several clients, so the poll is
  counted per session, so one noisy client cannot lock out another of the same account.
* **Uploads** are one at a time per user, held back by the server-wide cap of the class, and counted in bytes: the declared
  length of each upload spends the user's bytes per hour.
* **Named rules.** An entry point names the rule it is under (`RateRule`: chat, registration, forced garbage
  collection) and the gateway applies it: it reads the count and window from the settings and keys them. Registration (100
  per hour) and the forced garbage collection (one per 30 s) are for the whole server.
* **Sign-in attempts** are counted per account and address, failures only; an attempt in flight counts until it ends. A host
  asks the gateway to admit each sign-in (Rest, osu!, IRC and the osu-web endpoints alike) and ends it with the result of the
  login; the gateway alone decides that only an unknown user or a wrong password counts as a failure.
* **Open streams** are counted per user against the streams-open count of the user; a stream over it is refused.
* **Uploads of the osu! client** are taken in only from an address that has an open osu! client.
* **Memory** is constant per key: the limiter keeps a window of counts, not one entry per request, and drops an idle key by
  itself.

### Load policies

Taken from well-known cloud design patterns, limited to what this single process needs:

* **Throttling** caps the rate at which a client or kind of work is served.
* **Bulkhead** bounds concurrency per kind of work so that one slow kind (a beatmapset import, a leaderboard query) cannot
  use up every worker. An entry point declares its kind with `[AdmissionPolicy(Class = WorkClass.Listing)]`; the default
  is `Interactive`. A saturated class is denied (`ClassSaturated`) without touching the others, and every allowed request
  must be matched by one `Admission.Release(class)` when it ends. A route declares its class with
  `AdmissionPolicyAttribute` (the most specific declaration wins): list and search routes are `Listing`, uploads are
  `Upload`, streams are `Live`; everything else, packets and IRC lines included, is `Interactive`. The one
  exception is chosen by the gateway at request time from the session the token names: the bancho poll of an open osu! client
  (`POST /` on `c.` with the token of a Stable or StableTourney session) is `Poll`. A `Poll` still counts for concurrency and load (it shares the cap of
  `Interactive`, counted apart, and is shed with it) and has an allowance of its own (`rateLimits.poll`, 1200 per minute per session) instead
  of the actions, because a multiplayer round makes more than 120 polls a minute and would lock the client out; the sign-in (no or unknown token) and the osu-web
  endpoints stay `Interactive` and keep the actions allowance. Pictures are middleware, not routes: the image
  middleware admits each request as `Asset`, which meets only the capacity of its class (a picture request has no user).
* **Priority shedding** under overload drops the least valuable work first. The decision is a pure function of the
  `LoadSignal` and the class (`GatewayLimits.Sheds`).
* **Health** is derived from the same signal (`Admission.Health`) and read by `/health`, which answers `healthy`
  or `shedding`. It does not change the status code, so a probe does not restart a busy server.
* **Queue-based load leveling** is used only for work that can be derived again (rebuilding a derived file, a re-scan).
  Never for a request whose answer the client waits for or whose loss would lose data.

| Class | Work | Concurrency (default) | Shed from load |
|---|---|---|---|
| `Listing` | rankings, searches, listings | 32 | 0.90 |
| `Scores` | the score lists of the osu! client (`getscores`), counted with the reads (300 per minute per user) | 32 | 0.90 |
| `Upload` | replays, screenshots, avatars, beatmapsets | 8 | 0.90 |
| `Interactive` | gameplay, chat, rooms, accounts | 256 | 0.90 |
| `Poll` | the bancho poll of an open osu! client | 256 (shared with `Interactive`) | 0.90 |
| `Live` | SSE streams | 1024 | 0.90 |
| `Asset` | pictures on `a.`, `assets.`, `b.` and `osu.` `/ss` | 64 | 0.90 |

One load threshold, 0.9, applies to every class; health is `Healthy` below it and `Shedding` from it. Every allowance, threshold and cap is a server setting
stored in the database (`rateLimits`: `poll`, `windows`, `allowances`, and the concurrency caps and
threshold in `admission`; changed through `PATCH /v1/settings/rateLimits` or the console); the
composition root hands `Admission` a snapshot of it from memory, so a change applies to the next request without a restart.
The Gateway itself knows only `GatewayLimits`. A window and a cap must be positive (an allowance count of 0 or less is unlimited, and the Player's counts are never empty), and the load threshold is above 0 and at most 1.

The load is the larger of two measures. `RuntimeSampler` reports the use of the CPU, the memory and the thread pool at every
sample (`LoadSignal`), and the gateway measures its own work: the fullest of the must-serve classes `Interactive`, `Upload`,
`Live` and `Poll`, as running requests over the cap of the class. Health follows the larger.

The shedding is deliberately not the same for every class (owner decision 2026-12-02, "must-serve"). The must-serve classes
(gameplay and chat, uploads, streams, polls) are shed by the reported signal alone at the threshold and are otherwise held
at their cap. `Listing`, `Scores` and `Asset` are shed by the larger of the signal and the must-serve concurrency, so a
rush of listings or pictures gives way before gameplay is touched. `Scores` keeps its own cap of 32 requests in flight, which
leaderboards asked at every song-select change should stay below.

#### Audit of the queues for rebuildable work

No queue was added. The background workers are `BeatmapsetStorageWatcher` (rebuildable: re-scans the files),
`EmptyRoomCloser`, `SessionSweeper`, `SessionRetentionSweeper`, `DiagnosticsSampler` (periodic, nothing to level) and
the `EventDispatcher`. The other channels (`CommandWorker` of BasilBot, `IrcSession`, `SseHub`, `DiagnosticsFeed`) carry a
single connection's or stream's live traffic, which a client is waiting for, so they are not load-leveling candidates.

## How

```mermaid
flowchart LR
    R[Request] --> C{Capacity of the kind of work, and load}
    C -- Deny --> D[Host reports denial in its protocol]
    C -- Allow --> A[Authenticate: resolve the Session]
    A --> U{Allowance of the user for the kind of work}
    U -- Deny --> D
    U -- Allow --> M[Send message to the module]
```

Policies read an in-memory snapshot of their configuration, never the database on each request. The allowances and caps are
runtime-configurable.

## Invariants

* The gateway references the Application projects it guards with and nothing above them; no Application project references
  the gateway. It reads a session, never changes one.
* Every entry point (an HTTP route, a packet type, an IRC command) declares an admission policy. An entry point declares it
  by carrying `AdmissionPolicyAttribute` in its metadata. The rule should be enforced by a test that enumerates every route
  of the Rest host and of the two osu! routers (as mapped endpoints), every packet type of the osu! client (the whole
  `ClientPacketType` enum) and every IRC command, and that includes a positive control proving an entry point without the
  attribute is detected. No such test exists yet. The attribute only declares; a policy that applies no limit still counts
  as declared. The images served on `a.`/`assets.` are middleware, not routes, and are outside this rule.
* A denial is decided before business logic runs, and the refusal is the same whether or not the target exists.
* Bans and restrictions are not gateway concerns.

## Related code

* [`RateLimiter.cs`](../../Basil.Gateway/RateLimiting/RateLimiter.cs), [`LoginAttemptGuard.cs`](../../Basil.Gateway/RateLimiting/LoginAttemptGuard.cs) and [`SignInGate.cs`](../../Basil.Gateway/RateLimiting/SignInGate.cs) — the limiter, the login guard and the sign-in gate the hosts call.
* [`Admission.cs`](../../Basil.Gateway/Admission/Admission.cs) and [`GatewayLimits.cs`](../../Basil.Gateway/Limits/GatewayLimits.cs) — admission and its swappable limits snapshot.
* [`UploadRequest.cs`](../../Basil.Host.Shared/Http/UploadRequest.cs) and [`UploadForm.cs`](../../Basil.Host.Shared/Http/UploadForm.cs) — the limit, minimum data rate and streaming read of an upload, set per route by its kind. They stay in the hosts: they depend on ASP.NET and the stored settings, so they are not gateway policies.

## See also

* [`architecture.md`](architecture.md): where the gateway sits
* [`edge.md`](edge.md): what nginx holds in front of it
* [`diagnostics.md`](diagnostics.md): rejected requests are counted there
