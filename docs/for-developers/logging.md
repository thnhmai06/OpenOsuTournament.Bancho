# Logging

## Why

The old server logged every packet and request, which cost CPU under load and made the log unreadable. At its default
level Basil's log is a record of the server's **lifecycle**, so its volume follows the number of users, not the
traffic. The same log can show every request, packet and IRC line, switched on for one part of the server while it runs.

## What is logged

| Level | Column | Content | Volume follows |
|---|---|---|---|
| Critical | `CRT` | the server cannot go on | nothing |
| Error | `ERR` | an operation failed | failures |
| Warning | `WRN` | abnormal but continuing: a slow request, a `5xx` answer, a dropped item | incidents |
| Information (default) | `INF` | start and stop, login and logout, rooms and rounds, silences, console commands | users |
| Debug | `DBG` | why one operation was not taken in | traffic |
| Trace | `TRC` | every HTTP request, stable packet and IRC line | traffic |

## Line format

```text
MM-dd HH:mm:ss.fff LVL area     message                                        | t:xxxxxxxx s:N u:N
```

The first three columns have a fixed width, so the message always starts in the same column. A short message is padded
so the `|` part lines up. `LineFormatter` alone decides the format; the file, the console and the dashboard panel
(which shows the time without the date) use it.

The area comes from the source category: the module for `Basil.Application.<Module>` and
`Basil.Infrastructure.<Module>` (`session`, `mp`, `user`, `chat`, `bot`, `score`, `beatmap`, `ruleset`, `content`,
`cheat`, `diag`, `server`, `shared`, `db`), the host for `Basil.Host.*` (`stable`, `irc`, `cli`, and `http` for REST
and the shared host code), `http`, `session`, `mp`, `user` or `server` for the loggers of `Basil/Logging`, `server`,
`gateway`, `aspnet` and `db` for the rest.

## Message grammar

`<symbol> <keyword> <subject> [key=value]`: no sentences. The keywords are a closed list; add a new one here before
using it. A keyword has one meaning everywhere.

| Symbol | Meaning | Keywords | Colour |
|---|---|---|---|
| `+` | open, join, create | `login` `open` `join` `listen` `create` `install` | green |
| `-` | close, leave, delete | `logout` `close` `leave` `delete` `skip` | dim |
| `▶` | start | `start` `round` | blue |
| `■` | end | `stop` `end` | dim |
| `→` | in | `request` `packet` `line` `command` `report` | dim |
| `←` | out | `reply` | dim |
| `✗` | failure (Error, Critical) | `fail` | red |
| `!` | refused or unusual (Debug, Warning) | `slow` `error` `refuse` `drop` `retry` `force` `update` | yellow |
| `~` | change | `reload` `change` `progress` | blue |
| `⊘` | sanction | `silence` `restrict` `kick` | red |

Users are `name#id`, sessions `s:345`, rooms `r17`, rounds `r17.1`; durations and sizes carry their unit (`2140ms`,
`412B`). Name the placeholders of a session and user id `{SessionId}` and `{UserId}`: the `|` part then does not repeat
them. Messages of the framework keep their own wording.

Colour follows the part of the line, never the call site: level and symbol by the table above, the area cyan, the time,
the ids and exception stacks dim. The console is coloured only on a terminal without `NO_COLOR`; the dashboard maps the
same roles to its theme; the file has no colour codes.

## Correlation

* `t:` is the first eight characters of the trace id of the HTTP request being served; telemetry receives it whole.
* `s:` and `u:` come from the log scope a transport opens around the work of a session (`BeginSessionScope`): an osu!
  poll, one IRC line.
* A request line (`http`) is written outside that scope and has `t:` only; the lines of the same request share it.
* Event handlers run on their own queue, in the context of whoever published the event: their lines have the `t:`,
  `s:` and `u:` of the request or IRC line that caused it. An event published by a background worker (a BasilBot command runs
  on one) or by the console has none, so a lifecycle message still carries the ids of what it is about.
* `s:` and `u:` are who acted. The scope names its values `ActorSessionId` and `ActorUserId`, because a scope value
  replaces a message value of the same name. An id the message already shows is not repeated.

## How it is built

`Basil/Logging/ServerLogging.cs` configures [Serilog](https://serilog.net/) as the only provider:

* one rolling file, `Logs/basil-*.log`, UTF-8, rolled by `Logging:File:Rolling` (interval and size) and limited by
  `Logging:File:Retention` (age, count and total size; swept at startup and every six hours; the newest file is always
  kept); `Logging:File:Enabled` switches the file off;
* a console sink only with `--console 0` (what runs when stdin or stdout is redirected); the Compose container has a
  terminal for the dashboard, so its container log is the dashboard and the system log is the file in `Logs/`;
* the dashboard log panel, a fixed ring buffer, in the full mode (`--console 1`);
* optional OpenTelemetry log export when `OpenTelemetry:Logs` is on and an endpoint is set.

Every sink is written by one background thread behind a bounded queue (`Logging:QueueCapacity`, 10 000 by default).
When the queue is full the newest event is dropped and counted; the count is exposed in diagnostics. Logging therefore
never blocks the thread that produced the event and never grows without bound.

The levels are the standard `Logging:LogLevel` settings: `Default` is the lowest level, and any other key raises or
lowers it for a source prefix, the longest matching prefix winning. A change applies at once.

A message written per request, packet or line is declared with `[LoggerMessage]` (`RequestLog`, `StableLog`,
`IrcLog`), so it costs only a level check while it is off. Anything it would compute is behind `IsEnabled`.

`RequestLog` measures every HTTP request: slower than `Logging:SlowRequest` or answered `5xx` is a warning, every
other one is `Trace`. A live stream is never slow.

## Logging a business event

Log once, where the state changes, and let the event handlers do it. `LifecycleLog.cs` contains the handlers for user
connections, rooms, rounds and silences; a new lifecycle event gets a handler there, not a copy in each transport.
A transport may log a transport-specific failure, but not the business event again.

## Exceptions

An exception in a connection is isolated: it is logged, counted in diagnostics, and the connection is closed if its
state is unknown; the server keeps running. Thrown from a REST route, it becomes a `500` envelope without a stack.
A background service logs the failure and continues its loop.

## Invariants

* At the default level the log carries lifecycle events and incidents, not routine traffic.
* Every sink is behind the bounded async queue; a full queue drops and counts, never blocks or grows.
* No log message contains a password, a token or a certificate password. An HTTP request is logged without its query
  string and headers; the IRC trace masks `PASS`, `AUTHENTICATE`, `OPER`, `NICKSERV`,
  `NS`, channel keys, and what follows `identify` or `!mp password`.
* A value from outside cannot break a line: control characters are removed.
* File retention follows `Logging:File:Retention`; the defaults are 14 days, 30 files and 1 GB.
* A lifecycle event is logged once, by its handler, not by every entry point.

## Related code

* `Basil/Logging/ServerLogging.cs` — sinks, queue, level policy.
* `Basil/Logging/LineFormatter.cs` — the line format, the areas and the colours.
* `Basil/Logging/RequestLog.cs` — HTTP requests.
* `Basil/Logging/LifecycleLog.cs` — the lifecycle event handlers.
* `Basil/Logging/LogRetention.cs` — retention sweep.
* `Basil/Logging/TelemetrySetup.cs` — optional OpenTelemetry.
* `Basil.Host.Shared/Logging/SessionScope.cs`, `StableLog`, `IrcLog` — session scope and transport traces.
* `Basil.Host.Cli/Dashboard/` — the log panel buffer.

## See also

* [`../for-technicians/logging.md`](../for-technicians/logging.md) — log files, levels, retention and troubleshooting
* [`configuration.md`](../for-technicians/configuration.md) — `Logging` settings
* [`diagnostics.md`](diagnostics.md) — metrics and the dropped-event count
