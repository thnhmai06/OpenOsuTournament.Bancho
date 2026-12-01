# Logging for operators

## Overview

Basil writes operational log files to `Logs/` beside `Data/` and shows the same events in the dashboard (or on
stdout with `--console 0`). In the Compose deployment `Logs/` is `docker-data/Logs/` on
the host, and that is where to read the system log: the `basil` container owns a terminal for the dashboard, so
`docker compose logs basil` shows the dashboard, not the log.

The folder is created when the server starts.

## Log files

| Path | Contents |
|---|---|
| `Logs/basil-YYYYMMDD.log` | the log written on that day, or the next file of that day after a size roll |
| `Logs/basil-*.log` | older files kept for the retention period |

There are no per-session files: every line about a session carries its id, so filter by it (below). A `Logs/Sessions/`
folder left by an earlier version is no longer written or cleaned and may be deleted.

A file rolls at the next day or at **100 MB** (`Logging:File:Rolling`), whichever comes first, so a busy server may produce several files in one
day. There is no separate error file and no `latest.log` link: search the files of the day.

Files are deleted when they are older than `Logging:File:Retention:MaxAge` (14 days by default), beyond the newest
`MaxFiles` (30) or beyond a total of `MaxSize` (1 GB); the newest file is always kept. The check runs at startup and
every six hours. `Logging:File:Enabled` set to `false` writes no files.

## Log levels

The levels are the standard `Logging:LogLevel` settings in `Data/appsettings.json`:

```json
{
	"Logging": {
		"LogLevel": {
			"Default": "Information",
			"Microsoft": "Warning",
			"Microsoft.Hosting.Lifetime": "Information",
			"Microsoft.EntityFrameworkCore": "Warning",
			"System": "Warning"
		},
		"SlowRequest": "00:00:01"
	}
}
```

`Default` is the lowest level; the other keys are source prefixes, and the longest matching prefix wins. Supported
levels are `Trace`, `Debug`, `Information`, `Warning`, `Error`, `Critical` and `None`.

A server keeps its own `appsettings.json` across upgrades. `Trace` or `Debug` under `Default` or `Microsoft` logs every
request and database command and costs a lot of CPU under load: use the values above outside an investigation.

`Logging:LogLevel` applies **while the server runs**: edit the file, and the new level is used from the next event, on
the file, the console and the dashboard alike. `Logging:SlowRequest` applies after a restart.

To investigate, raise the detail of one part only, and remove the entry afterwards:

| Setting under `Logging:LogLevel` | Shows |
|---|---|
| `"Basil.Logging.RequestLog": "Trace"` | every HTTP request with its status and duration |
| `"Basil.Host.Stable": "Trace"` | every osu! packet received and the size of every answer |
| `"Basil.Host.Irc": "Trace"` | every IRC line received, **including chat messages**; passwords are masked |
| `"Basil": "Debug"` | refusals: requests, packets, lines and commands that were not taken in |

## Reading the log

```text
12-01 14:03:22.130 INF session  + login stable peppy#2 s:345
12-01 14:06:03.214 WRN http     ! slow POST /web/osu-submit-modular-selector.php 200 2140ms | t:9c1e2d3f
12-01 14:06:05.009 ERR stable   ✗ fail packet MatchChangeSettings             | t:1f2e3d4c s:345 u:2
    InvalidOperationException: Sequence contains no elements
       at Basil.Application.Multiplayer.Objects.Rooms.Room.ChangeSettings(...)
```

From left to right: month, day and local time of the server; the level (`TRC`, `DBG`, `INF`, `WRN`, `ERR`, `CRT`); the
part of the server; the message; and, after `|`, the ids that tie lines together: `t:` the HTTP request, `s:` the
session, `u:` the user. An exception follows on indented lines.

A message starts with a symbol and a word: `+` opened or joined, `-` closed or left, `▶` started, `■` ended, `→` came
in, `←` went out, `✗` failed, `!` refused or unusual, `~` changed, `⊘` a sanction. Users are written `name#id`, rooms
`r17`, rounds `r17.1`.

The `|` part names who caused the line: `t:` the request, `s:` and `u:` the session and user that acted. A line caused
by the server itself, the console or a BasilBot command has none.

```bash
grep -w 's:345' Logs/basil-*.log                     # one session
grep -E 'u:2\b|#2\b' Logs/basil-*.log                 # one user
grep 't:1f2e3d4c' Logs/basil-*.log                   # one HTTP request
grep -E '^\S+ \S+ (WRN|ERR|CRT) ' Logs/basil-*.log    # only what went wrong
grep -E '^\S+ \S+ \w{3} mp ' Logs/basil-*.log          # one part of the server
```

An HTTP request is logged without its query string and headers. An endpoint that answers `500` appears with its
exception; the response itself carries no stack. Counts of packets, IRC lines and requests are metrics, in the
dashboard and `/v1/diagnostics`.

With `--console 0` on a terminal the lines are coloured, unless `NO_COLOR` is set. The files never contain colour codes.

## Dropped events

The file writer runs behind a bounded queue (`Logging:QueueCapacity`, 10 000 by default). If the disk cannot keep up,
the newest events are dropped rather than blocking the server; the dashboard and diagnostics show how many were lost.
A non-zero count means the log is incomplete for that period.

## Troubleshooting

### Logs are missing

1. The server can create and write `Logs/` (in Docker, the host folder belongs to user `1654`).
2. You are looking in the folder the server runs from (`docker-data/Logs/` in Docker), not in the source tree.
3. In Docker, `Logs/` is bind-mounted (the Compose file does it), so the files survive the container.

### There is not enough detail

Add one of the entries of [Log levels](#log-levels) (or set `Logging:LogLevel:Default` to `Debug`). The change applies at
once. Reproduce the problem, collect the files, then remove the entry.

### The log is taking too much disk space

Retention is 14 days, 30 files and 1 GB, rolled daily or at 100 MB. Lower `Logging:File:Retention` to keep less, or send stdout to
an external log collector.

## See also

* [`logging.md`](../for-developers/logging.md) — logging internals and lifecycle events
* [`configuration.md`](configuration.md) — all deployment settings
* [`troubleshooting.md`](troubleshooting.md) — operational troubleshooting
