# User stories and system specification

## Why this page exists

Basil is the backend of professional osu! tournaments. Its defects are rarely crashes: they are small behaviours that
are wrong for the people using it (a host who cannot change the mods from the game, a player who cannot download the
map of the room, a ranked set that osu!direct shows as approved). A behaviour can only be called wrong against a
statement of what it should be, so this page is that statement.

It is the specification of the whole system as the owner wants it, written as user stories. It was settled in an
interview with the owner on 2026-12-01. It is the reference for:

* tracing the code (Domain, then client to server, then server to client) and recording every deviation in
  `plans/review/release-1.0.md`;
* the regression tests (each story is a contract a test can pin);
* the rest of the documentation, which must be brought in line with it (see [Documents to update](#documents-to-update)).

Where this page and older documentation or code disagree, this page wins. Where this page says nothing, the osu!
(stable) behaviour of [bancho.py](https://github.com/osuAkatsuki/bancho.py) applies, inside Basil's rules (`AGENTS.md`).

The code does not follow this page yet: the Domain has not been rebuilt around it. Each deviation is a finding in
`plans/review/release-1.0.md`, and the findings are the work list for that rebuild.

## How to read it

Each story has an id, the actor, what they do, the rule that must hold, and the source of the rule:

| Source | Meaning |
| --- | --- |
| `bancho` | The behaviour of bancho.py; check its code while tracing. |
| `osu` | The behaviour of osu! itself, as the osu! wiki describes it. |
| `owner` | A decision of the owner that differs from, or adds to, bancho.py and osu!. |
| `main` | The behaviour the `main` branch already had; `develop` must not regress it. |

"Signed in" means any session of a real account (osu! client, tourney client, IRC or API); there is no anonymous use.

## Glossary

| Term | Meaning |
| --- | --- |
| Normal room | A room opened from the osu! client's multiplayer screen, to play together. It exists only while it runs. |
| Tournament room | A room opened with `!mp make`, `!mp makeprivate` or the API, to host a match that is managed and recorded. |
| RoomId | The number of a room on the osu! wire (`MatchJoin`, `osump://<RoomId>/<password>`). Reused after the room closes. A user sees it only for a normal room, which has no MatchId: in its invite link and in the name of its channel (`#mp_r<RoomId>`); every other surface names a room by its MatchId. |
| MatchId | The number of a tournament room's match. Never reused. It names the tournament room on every surface a user sees: `/v1/rooms/{MatchId}`, `/v1/matches/{MatchId}`, `#mp_<MatchId>`, `!mp`, BasilBot's replies. A normal room has none. |
| Match report | The record of a tournament match (osu!'s "match history"): results, gameplay and the people in it. Survives the room. |
| Room record | The live state of an open tournament room: everything needed to watch and manage it, as an observing client sees it. |
| Slot number | A slot of a room is numbered 1 to 16 everywhere: Domain, Application, API, BasilBot, console, documentation and code. Only the osu! wire numbers slots from 0; the host converts at that one boundary. |
| Under authority | A target is under an actor when the actor's authority covers the target's privileges (see [Authority over users](#authority-over-users)). |

## Roles

### Account privileges (`UserPrivileges`)

| Privilege | Who | What it adds |
| --- | --- | --- |
| `Player` | Every account, always | Plays, chats, spectates, joins rooms. Manages nothing. Can never be removed. |
| `Supporter` | Every account by default | The osu! supporter perks (osu!direct browsing). Still an ordinary player. |
| `Tournament` | Multiplayer management | Manages tournament rooms and the people in them: makes tournament rooms, acts as the creator in every tournament room and as the host in every normal room, uses the tourney client, reads private tournament matches and sees hidden beatmapsets. No power over accounts. |
| `Moderator` | People and content management | Creates, changes, silences and deletes accounts that hold no staff privilege, manages content (beatmaps, scores, channels, announcements, menu, FAQ, screenshots). |
| `Developer` | System management | Every section of the settings, the locks, diagnostics, recalculation, beatmap reloads, shutdown and restart. No power over people. |
| `Owner` | Staff management | The only privilege that grants and removes staff privileges (`Moderator`, `Developer`, `Tournament`, `Owner`). An action on a staff account needs the privilege of the action and `Owner`. Nothing else. |

Privileges are independent bits: each action belongs to exactly one privilege, nothing implies another, and an account
that should do several things holds several privileges. A staff account is one that holds `Moderator`, `Developer`,
`Tournament` or `Owner`. `owner`

```text
Moderator    manages people and content
Developer    manages the system
Tournament   manages multiplayer
Owner        manages the staff: grants staff privileges, and is needed besides the privilege of the action to act on a staff account
Supporter, Player
```

Only the console stands above every privilege.

There is no audience role: someone outside a room is a Viewer of it (below).

### Room roles (`RoomPrivileges`)

| Role | Who | What it adds |
| --- | --- | --- |
| Viewer | Anyone not in the room | Sees what the room allows (tournament rooms only, and not `makeprivate` ones). |
| Player | Seated in the room | Plays. |
| Host | The player holding the host | Manages the room at the multiplayer level. In a tournament room, only through the osu! client's host controls (map, mods, settings, slot locks, start, host transfer); a referee takes the host away with `!mp clearhost`. |
| Referee | Added by the creator (tournament rooms) | Manages the room at the tournament level, like the creator, except the referee list. |
| Creator | Opened the tournament room | Everything in the room, including the referees. |

### Effective power in a room

The power of an actor in a room is the higher of two things: the room role they hold, and the room power their account
privileges give. `Tournament` gives creator power in every tournament room, whether or not the user is in it. A
`Player` added as a referee manages that room although they have no `Tournament`. In a normal room the console and
`Tournament` hold the host's power, in the room or out of it. `owner`

## The two kinds of room

| | Normal room | Tournament room |
| --- | --- | --- |
| Opened by | Any Player, from the osu! client | `Tournament`, with `!mp make`, `!mp makeprivate` or `POST /v1/rooms` |
| Identity | RoomId only | MatchId for users, RoomId on the wire |
| Lobby | Listed | Never listed |
| Entry | From the lobby; password if one is set | Only with the room and its password (the invite link); no `!mp join` |
| Password | Optional, set by the host | Always present: generated at random when none is given |
| Privacy | Never private; the password only gates entry | `makeprivate` hides the room from Viewers |
| Chat | `#multiplayer` in the client, for the people in the room only | `#mp_<MatchId>` (shown as `#multiplayer` in the client) |
| Match report | Not kept | Kept, readable after the room closes |
| Live API, tourney client | No | Yes |
| Referees, separate creator | No | Yes, up to 8 referees |
| `!mp` | Every command except the referee ones | Every command |
| When empty | Closed at once | Closed after 15 minutes empty |
| Anticheat alerts go to | The room's chat, publicly | The room's staff (creator and referees) |

A normal room is a temporary place to play together. A tournament room is the container of one managed match. The
difference is purpose, not only permission. `owner`

## User stories

### Accounts and sign-in (ACC)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| ACC-1 | Anyone | Registers from the osu! client. | Accepted when the name is valid and registration is open in the settings. The account gets `Player` and `Supporter`. | owner, bancho |
| ACC-2 | Developer | Opens or closes registration. | A settings switch. | owner |
| ACC-3 | Moderator, console | Creates an account with chosen privileges. | A staff privilege also needs `Owner`. | owner |
| ACC-4 | Player | Signs in with the osu! client. | One osu! client per account: refused with "User already logged in." while the existing one is active; replaceable once silent for 10 s; expired (closed by the server) once silent for 300 s. | bancho |
| ACC-5 | Tournament | Signs in with the tourney client. | Needs `Tournament`. Exempt from the one-session rule: many tourney sessions per account at once (one per slot plus the manager). Expired once silent for 300 s. | owner, bancho |
| ACC-6 | Player | Signs in over IRC and the API alongside the osu! client. | Each kind is its own session. IRC: replaceable after 10 s, expired after 300 s silent. API: every sign-in is a new session, never replaced, expired after 8 h silent. | owner |
| ACC-7 | Player | Changes their password. | Gives the old one. At least 8 characters (checked at registration and change). No e-mail, no recovery flow. | owner |
| ACC-10 | System | Checks a password at sign-in. | bcrypt (cost 10) of the md5 the client sends; a successful check is remembered in memory until the password changes, as bancho.py, so a reconnect costs nothing. Online guessing is stopped by the Gateway (5 failures per 15 min per address and account, then a 15-min lockout). | owner, bancho |
| ACC-8 | Player | Signs out everywhere. | Closes every session of the account. | owner |
| ACC-9 | Moderator, console | Deletes an account. | The only way to remove someone; there is no restriction. A staff account also needs `Owner`. | owner |

### Authority over users (USR)

Every action on another account needs the privilege of the action. When the target is a staff account (it holds
`Moderator`, `Developer`, `Tournament` or `Owner`) the actor also needs `Owner`; an Owner acts on other Owners too.
Acting on oneself is exempt, except that nobody silences or unsilences themselves.

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| USR-1 | Signed in | Reads a public profile (name, country, avatar, statistics, online). | Open to every signed-in user. | owner |
| USR-2 | Player | Changes their own name and country. | Refused while the `Profiles` lock is on (a Developer may keep it on during a tournament). A Moderator is not held by the lock. | owner |
| USR-3 | Player | Sets or removes their own avatar. | Upload limits apply. | owner |
| USR-4 | Player | Sets their away message and friends-only messages. | Only the user (and the console). | owner |
| USR-5 | Player | Adds and removes friends and blocks, reads their lists. | Only the user; the console may read the lists. | owner |
| USR-6 | Moderator | Changes the name, country, avatar or password of a user. | A staff target also needs `Owner`. | owner |
| USR-7 | Moderator | Silences and unsilences a user; a staff target also needs `Owner`. | A silenced user reads but cannot send anywhere (channels, private messages, `#mp`). They may still play and join rooms. | owner |
| USR-8 | Moderator | Signs a user out of the server. | Closes every session. A staff target also needs `Owner`. | owner |
| USR-9 | Moderator | Grants or removes `Supporter`. | A staff target also needs `Owner`. | owner |
| USR-10 | Owner, console | Grants and removes the staff privileges (`Moderator`, `Developer`, `Tournament`, `Owner`) on any account, Owners included. | `Player` is never removed. Without the console, no account is left that can grant `Owner` once the last Owner loses it. | owner |
| USR-11 | Developer | — | Has no power over users. | owner |
| USR-12 | Tournament | — | Has no power over accounts; acts on people only inside rooms (kick, ban, move, team, host). | owner |

### Normal rooms (NR)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| NR-1 | Player | Opens a room from the multiplayer screen. | The opener is seated as host. The room is listed in the lobby. One room per person (the opener sits in it). | bancho |
| NR-2 | Player | Joins a room from the lobby. | With the password when one is set. | bancho |
| NR-3 | Host | Changes the map, mods, team mode, win condition, size, name and password from the game. | As bancho.py. With freemod off the host's mods are the room's mods; with freemod on, the host's speed-changing mods go to the room and the rest to the host's slot. | bancho |
| NR-4 | Player | Changes their own mods with freemod on. | Speed-changing mods are not theirs to choose; other players' changes from the host are ignored when freemod is off. | bancho |
| NR-5 | Host | Uses every `!mp` command except `addref`, `removeref`, `listrefs`, typed in `#multiplayer`. | See [Room commands](#room-commands). | owner |
| NR-6 | Host | Kicks, bans, moves, transfers the host, invites, locks, closes. | In the game or with `!mp`. `close` frees a full room at once. | owner |
| NR-7 | Player | Chats in `#multiplayer`. | Only the people in the room read it. | bancho, owner |
| NR-8 | System | Frees the room when its last player leaves. | At once; no match report is kept. | owner |
| NR-9 | Anyone outside | Sees nothing of the room beyond the lobby listing. | No API, no live view, no tourney client. | owner |

### Tournament rooms (TR)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| TR-1 | Tournament | Makes a room with `!mp make <name>` or `POST /v1/rooms`. | The reply gives the MatchId, the channel and the invite link with the password. At most 32 open tournament rooms per account (a setting, Developer). | owner |
| TR-2 | Tournament | Makes a private room with `!mp makeprivate <name>`. | Same as TR-1; the room is hidden from Viewers. | owner |
| TR-3 | Player without `Tournament` | Tries to make a tournament room. | Refused. | owner |
| TR-4 | System | Seats the creator as host when they are online in the osu! client and in no room. | Whichever way the room was made. A creator already in a room stays there. | owner |
| TR-5 | System | Gives every tournament room a password. | Generated at random when none was given, and sent to the creator with the link. | owner |
| TR-6 | Referee | Sets the password with `!mp password <text>`. | Any text. Without text, a new random password; never empty. | owner |
| TR-7 | Player | Joins with the invite link (room and password). | No other way in for a player: not listed. No invite list is stored. Nothing protects the password against guessing beyond its strength (owner's choice). | owner |
| TR-7a | Creator, Referee, Tournament | Re-enters the room with `!mp join <MatchId>` after being out. | Without the password; refused to anyone else. | owner |
| TR-8 | Creator | Adds and removes referees. | Only the creator (and `Tournament`); at most 8. A referee cannot change the referee list. | osu |
| TR-9 | Referee | Manages the room with every `!mp` command and the API room commands. | Like the creator, except the referee list. | osu, owner |
| TR-10 | Player | Is disconnected or leaves mid-round and comes back with the link. | As bancho.py (round, slot, team). | bancho |
| TR-11 | System | Keeps an empty room open for 15 minutes, warning before it closes. | Then closes it and ends the match. | owner |
| TR-12 | Viewer | Reads the room record, the match report and `#mp_<MatchId>` of a `make` room. | Read only. | owner |
| TR-13 | Viewer | Looks for a `makeprivate` room. | Answered as if it did not exist, everywhere. Only the creator, the referees, the people in the room, `Tournament`, Moderators and Owners see it; Moderators and Owners read only. | owner |
| TR-14 | Silenced player | Plays in a tournament room. | Allowed by the server; whether they may play is the referees' call. | owner |

### Room commands

There is no remote control: a command that acts on a room is typed in that room's channel (`#mp_<MatchId>`, or
`#multiplayer` in the osu! client). There is no `!mp in`, `!mp out` or `@<MatchId>(…)`. To manage a room, join its
channel. `owner`

A running round locks what the round is played with: the beatmap, mode, mods, freemod, team type, win condition and
size, and the slots, teams included. Everything else (name, password, privacy) can change during a round. `owner`

In a tournament room the host keeps the host controls of the osu! client: map, mods, settings, slot locks, start and
host transfer. The `!mp` and API room commands are the referees'. A referee who does not want the host to change the
room takes the host away with `!mp clearhost`. `owner`

Where each command may be typed:

| Command | Where | Reply |
| --- | --- | --- |
| `!mp help` | Anywhere | Always in a private message |
| `!mp make`, `!mp makeprivate`, `!mp join <MatchId>` | Private message or a general channel; never in a room channel | Where typed |
| Every other `!mp` command | The room's channel only; elsewhere the reply says it must be sent in a room's channel | The room's channel |

"Normal" is what the host of a normal room may use; "Tournament" is the lowest room role that may use it in a
tournament room (Tournament acts as the creator).

| Command | Normal (host) | Tournament |
| --- | --- | --- |
| `make`, `makeprivate` | — | `Tournament` account privilege |
| `join <MatchId>` | — (the lobby is the way in) | Creator, Referee, `Tournament`: re-enter without the password after being out. Others use the link. |
| `start [seconds]`, `abort`, `timer`, `aborttimer` | ✓ | Referee |
| `map`, `mods`, `name`, `password`, `size` | ✓ | Referee |
| `set` (team mode, win condition, size) | ✓ | Referee; outside a running round |
| `settings`, `listbans` | ✓ | Viewer |
| `host`, `clearhost` | ✓ | Referee |
| `invite`, `kick`, `ban`, `unban` | ✓ | Referee |
| `move`, `team`, `lock`, `unlock` | ✓ | Referee |
| `close` | ✓ | Referee |
| `private on\|off` | — | Referee: switches between `make` and `makeprivate`; turning it on cuts Viewers off at once (streams closed, removed from `#mp`) |
| `addref`, `removeref` | — | Creator |
| `listrefs` | — | Referee |

`banlist` is renamed `listbans`. `owner`

### Spectating (SPEC)

Spectating is one concept, whether through the osu! client or the API.

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| SPEC-1 | Signed in | Spectates a player in the osu! client or with `/v1/users/{id}/spectate`. | Allowed even when the player is in a `makeprivate` room. | owner |
| SPEC-2 | Player | Spectates a second player while already spectating one. | In the osu! client, the spectator moves to the new player, as bancho.py does. An API stream keeps the player it was opened on: a switch in the client does not move or end it. | bancho, owner |
| SPEC-3 | Tournament | Spectates many players at once. | No limit beyond the stream limit (API-4). | owner |
| SPEC-4 | Signed in | Opens the API stream of an offline player. | Refused. | owner |
| SPEC-5 | Player | Spectates themselves through the API. | Allowed; their client does not show that spectator. | owner |
| SPEC-6 | Player | Is blocked by the player they want to watch. | Allowed: a block does not touch spectating. | owner |
| SPEC-7 | System | Forwards every spectating bundle, whatever its action. | | bancho |

### Tourney client (TC)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| TC-1 | Tournament | Watches a tournament room with the tourney client. | `make` rooms without the password; `makeprivate` rooms by role (every tourney client holds `Tournament`). | owner, bancho |
| TC-2 | Tournament | Asks for a normal room. | Not found. | owner |
| TC-3 | Tournament | Reads and writes `#mp_<MatchId>` from the tourney client. | `Tournament` writes from every client (owner, 2026-12-02). | owner |

### Match report and room record (API)

A resource that can be live is one SSE route: an offline object sends a snapshot and the connection closes; a live
object sends a snapshot, then events, until it ends with `closed`. Static resources are plain JSON. `owner`

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| API-1 | Viewer | Reads `/v1/matches/{MatchId}`, the match report: results, gameplay, people. | SSE. Finished match: snapshot, then close. Running: snapshot, then events. Tournament rooms only; `makeprivate` by role. | owner |
| API-2 | Viewer | Reads `/v1/rooms/{MatchId}`, the room record: everything to watch and manage the room. | SSE, live while the room is open; a closed room is not found (its report is under `/v1/matches`). Tournament rooms only. | owner |
| API-3 | Viewer | Asks for a normal room on either route. | Not found: a normal room has no MatchId. | owner |
| API-4 | Signed in | Opens any stream. | A token is required. The per-user stream limit applies, spectate streams included. | owner |
| API-5 | System | Feeds the streams. | From the room's events, never by re-reading the report or the room on a timer. | owner |
| API-6 | Signed in | Reads `/v1/users/{id}`. | Plain JSON. | owner |

### Chat (CHAT)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| CHAT-1 | Moderator | Creates, configures and deletes general channels with `!channel` or the API. | Each has a read privilege, a write privilege, autojoin and visibility. | owner |
| CHAT-2 | Player | Is joined to the autojoin channels at sign-in. | Defaults: `#osu` (players read and write), `#announce` (all read, Moderators write), `#lobby`. API sessions hold no chat presence. | owner, bancho |
| CHAT-3 | Player | Sends a private message. | Refused when the recipient blocks them or accepts friends only, unless the sender is a Moderator. BasilBot always accepts. | bancho, owner |
| CHAT-4 | Silenced user | Sends a message anywhere. | Refused; reading still works. | osu |
| CHAT-5 | Player | Joins a channel late. | Sees no earlier messages: no history is kept. | owner |
| CHAT-6 | Player | Chats in `#spectator`. | The spectated player and their spectators only. | bancho |
| CHAT-7 | IRC user | Does any of the above over IRC. | Same rules as the osu! client. | owner |

### BasilBot (BOT)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| BOT-1 | Signed in | Uses `!help`, `!roll`, `!where`, `!faq`. | Open to all. | owner |
| BOT-2 | Moderator | Edits FAQ entries, manages channels with `!channel list/create/set/delete`. | | owner |
| BOT-3 | Moderator | Silences and unsilences with `!silence <user> <duration> <reason>` and `!unsilence <user>`. | A staff target also needs `Owner`. New command. | owner |
| BOT-4 | Signed in | Runs any command. | With their own privileges, never BasilBot's. | owner |
| — | — | Not provided: pp commands (`!recent`, `!with`, `!np`), admin commands (`!alert`, `!addpriv`, `!map`). | The API and the console cover them. | owner |

### Beatmaps and osu!direct (MAP)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| MAP-1 | Moderator | Uploads an `.osz`, or the operator drops files in `Data/` and scans. | No mirror, no osu! API. | owner, main |
| MAP-2 | Moderator | Sets a set's status. | The status decides the leaderboard only, never whether a room may play the map. | owner |
| MAP-3 | Moderator | Hides a set. | Players do not see it in osu!direct or search; `Tournament` and Moderators do (unannounced mappools). | owner |
| MAP-4 | Supporter | Browses osu!direct. | The client opens the browser from the Supporter bit sent at sign-in; the search endpoints only need a signed-in, online player. | bancho |
| MAP-5 | Player | Downloads a set (for example from a room). | Open to every Player; not gated by Supporter. | bancho |
| MAP-6 | Supporter | Reads the osu!direct lines. | Status in the osu!api numbering, stars to two decimals, the difficulty's own mode, as `main` and bancho.py write them. | main, bancho |
| MAP-7 | Host | Picks a map the server does not have. | Allowed by hash; players without it are "no map" and the round cannot start for them. | bancho |
| MAP-8 | Developer | Recalculates stars and pp. | | owner |

### Scores (SCORE)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| SCORE-1 | Player | Submits a solo or multiplayer play. | Stored with its replay; pp computed for display only. | bancho, owner |
| SCORE-2 | Player | Reads the in-game leaderboard. | Ranked, Approved and Loved sets; ordered by score; every tab (global, country, friends, mods). | bancho |
| SCORE-3 | Referee | Reads the result of a round. | Decided by the room's win condition (score, accuracy, combo, ScoreV2), never by pp. | owner |
| SCORE-4 | Signed in | Reads a user's statistics. | Total score, ranked score, play count; no pp ranking. | owner |
| SCORE-5 | System | Checks a submission (client hash, flags). | Suspicious scores are reported privately to the room's staff and/or Moderators; never public; no automatic action. | owner |

### Content (CONTENT)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| CONTENT-1 | Moderator | Announces to everyone or to chosen users. | | owner |
| CONTENT-2 | Moderator | Changes the client menu (banners, seasonal backgrounds, icon). | | owner |
| CONTENT-3 | Moderator | Lists and deletes screenshots. | | owner |
| CONTENT-4 | Player | Uploads a screenshot from the client. | Upload limits apply. | bancho |

### System (SYS)

| Id | Actor | Story | Rule | Source |
| --- | --- | --- | --- | --- |
| SYS-1 | Developer | Reads diagnostics, live diagnostics, collects garbage, clears caches, resets the exception table. | | owner |
| SYS-2 | — | — | The rulesets are fixed per Basil version and ship with it, trimmed to what the calculation loads; there is no ruleset management. A newer ruleset comes with a newer Basil. | owner |
| SYS-3 | Developer | Changes the settings and the locks. | Every section. A lock holds the users who act on themselves; whoever holds the privilege that manages the locked area is not held. | owner |
| SYS-4 | Developer, console | Shuts down or restarts the server, with a notice to clients. | | owner |
| SYS-5 | Any client of the osu! (stable) client not covered above | Presence, statistics, friends, error reports, beatmap info, replays, menu. | As bancho.py, inside Basil's rules. | bancho |

## Permission tables

### Actions on accounts

✓ allowed; "self" only on one's own account; "player" only on an account that holds no staff privilege (`Moderator`,
`Developer`, `Tournament`, `Owner`). Every role has the "self" rights of a Player. An action on a staff account needs the
privilege of the action and `Owner`: a Moderator who also holds `Owner` acts on every account, Owners included.

| Action | Player | Moderator | Developer | Tournament | Owner | Console |
| --- | --- | --- | --- | --- | --- | --- |
| Read a public profile | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Name, country, avatar, rank | self (unless locked; rank never) | player | self | self | self | ✓ |
| Password | self (with the old one) | player | self | self | self | ✓ |
| Away message, friends-only messages | self | self | self | self | self | ✓ |
| Friends, blocks | self | self | self | self | self | read only |
| Silence, unsilence | — | player | — | — | — | ✓ |
| Sign out of the server | self | player | self | self | self | ✓ |
| Grant or remove `Supporter` | — | player | — | — | — | ✓ |
| Grant or remove `Moderator`, `Developer`, `Tournament`, `Owner` | — | — | — | — | ✓ | ✓ |
| Create, delete accounts | — | player | — | — | — | ✓ |

### Actions in rooms

The lowest role that may act; the effective role is the higher of the room role and `Tournament` (creator power in
tournament rooms, host power in normal rooms).

| Action | Normal room | Tournament room (`make`) | Tournament room (`makeprivate`) |
| --- | --- | --- | --- |
| See the room exists | Lobby listing (everyone) | Viewer | Player, Referee, Creator, `Tournament` |
| Join | Everyone (password if set) | Anyone with the link | Anyone with the link |
| Read the chat | Player | Viewer | Player |
| Write the chat | Player | Player, from any client | Player |
| Read the room record and the report | — | Viewer | Player |
| Tourney client | — | `Tournament` | `Tournament` |
| Change own slot, team, mods (freemod), ready | Player | Player | Player |
| Gameplay and settings commands | Host | Referee (the host from the osu! client) | Referee (the host from the osu! client) |
| People commands (kick, ban, move, host, invite, lock) | Host | Referee | Referee |
| Close | Host | Referee | Referee |
| Referee list | — | Creator | Creator |

### Content and system

`Owner` adds nothing here: an Owner who should do these holds the privilege that owns them.

| Action | Moderator | Developer | Console |
| --- | --- | --- | --- |
| Beatmaps (upload, status, hide) | ✓ | — | ✓ |
| General channels | ✓ | — | ✓ |
| Announcements | ✓ | — | ✓ |
| Client menu, FAQ, screenshots | ✓ | — | ✓ |
| Diagnostics | — | ✓ | ✓ |
| Recalculation, beatmap reloads | — | ✓ | ✓ |
| Settings, locks | — | ✓ | ✓ |
| Shutdown, restart | — | ✓ | ✓ |

## Capacity and limits

### Target

Basil serves **2 000 concurrent sessions** (each osu! client, tourney client, IRC connection and API session counts
once) on one machine the size of the owner's `mocha`: 8 threads (4 cores), 16 GB, with Basil, PostgreSQL and nginx on
it. The W15 load run measured a ceiling of 1 200 sessions on 4 of those threads; the target needs the optimisations of
F-124, F-126 and F-127, not only tuning. `owner`

A load run passes when, up to 2 000 sessions:

* no request of any channel is refused for load (0 % 503);
* p95 latency stays within poll 200 ms, getscores 500 ms, score submission 1 000 ms;
* the server neither restarts nor runs out of memory.

Above 2 000 sessions (stress, spike) refusals are allowed, but evenly across channels, with no crash and no lost data.
Under load no feature is sacrificed for another: one load threshold (0.9) applies to every class of work, replacing the
earlier threshold of 0.7 for listings and assets. `owner`

### Values

| Limit | Value | Where |
| --- | --- | --- |
| Poll allowance | 1 200 per minute per session; `Tournament` is not multiplied | Gateway |
| Actions allowance (gameplay, rooms, accounts and every API change, counted once) | 120 per minute per user; 480 for `Tournament`, 240 for `Moderator`, `Developer`, `Owner` | Gateway |
| Reads allowance (listings, searches, leaderboards, `getscores`) | 300 per minute per user; 1 200 for `Tournament`, 600 for `Moderator`, `Developer`, `Owner` | Gateway |
| Chat allowance (`!mp` included) | 10 per 5 s per user, 40 for `Tournament` | Gateway |
| Uploads allowance | 30 per minute, one at a time, 1 GiB per hour per user; 120 per minute and 4 GiB for `Tournament` | Gateway |
| Streams allowance | 60 opened per minute and 20 open at once per user (spectate streams included); 240 and 80 for `Tournament` | Gateway |
| Allowances per privilege | each privilege sets its own count per category (empty: the Player's; 0 or less: unlimited); an account gets the highest among its privileges | Gateway |
| Concurrency: interactive, listing, scores, upload, live, asset | 256, 32, 32, 8, 1 024, 64 | Gateway |
| Load threshold | 0.9 for every class; interactive, upload, live and poll work is shed on the process load alone, the others also when must-serve work passes 0.9 of its cap | Gateway |
| Sign-in failures | 5 per 15 minutes per address and account (×10 per address), then a 15-minute lockout | Settings |
| Password | bcrypt cost 10 of the client's md5; successful checks remembered in memory until the password changes; at least 8 characters | Sessions |
| Registrations | 100 per hour per server; open registration on or off | Settings |
| Upload sizes | `.osz` 100 MiB; screenshot 10 MiB (8 192 px); menu image 10 MiB; avatar 5 MiB (4 096 px) | Settings |
| Sessions | osu! client and IRC: replaceable after 10 s silent, expired after 300 s; tourney client: many at once, expired after 300 s; API: never replaced, expired after 8 h | Domain |
| Rooms | 2 to 16 players, slots numbered 1 to 16; normal: one per person, closed when empty; tournament: at most 32 open per account (a setting), closed after 15 minutes empty; 60 s to load | Domain, Application |
| `Rooms` lock | when on, nobody but `Tournament` opens a room of either kind; open rooms are not touched | Settings |
| Countdown | 1 s to 1 h | BasilBot |
| Chat message | 2 000 characters (osu! wire 450, IRC line 512 bytes) | Domain, hosts |
| pp waits | score waits 5 s for pp; a round waits 10 s for scores | Settings |

Not done: a priority of one channel over another under load, and a server-wide ceiling on tournament rooms. `owner`

## Decisions that change current behaviour

Taken in the interviews; each is a change to make, recorded in `plans/review/release-1.0.md`.

1. Two kinds of room: only `Tournament` makes tournament rooms; the game's multiplayer screen makes normal rooms, which
   have no MatchId, no report, no API and close at once when empty.
2. Tournament rooms are never listed, need the link (room and password) to join and always have a password; only the
   creator, referees and `Tournament` re-enter with `!mp join`.
3. `makeprivate` hides a room from Viewers, and `!mp private on|off` switches it; a password never makes anything
   private.
4. Referees: only the creator manages the list, at most 8.
5. The tourney client needs `Tournament`, watches tournament rooms only, and reads `#mp` without writing unless the
   account is a referee.
6. Spectating: in the osu! client a second spectate moves the spectator to the new player (bancho.py); an API
   stream keeps the player it was opened on; a block does not stop a spectator; an offline
   player is refused on the API.
7. A live resource is one SSE route (`/v1/rooms/{id}/live` merges into `/v1/rooms/{id}`); this replaces the rule of
   `AGENTS.md` that a live stream is a route of its own.
8. Registration gives `Player` and `Supporter`; passwords of at least 8 characters.
9. No restriction; `Player` is never removed; Moderators silence.
10. Privileges are independent bits; each action belongs to one privilege and nothing implies another. Tournament
    manages multiplayer, Moderator people and content, Developer the system, Owner the staff: only Owner grants and
    removes `Moderator`, `Developer`, `Tournament` and `Owner`, and an action on a staff account needs the privilege of
    the action and `Owner`, Owners included. Replaces the branches under Owner. `owner`, 2026-12-03
11. osu!direct browsing and map download are separate, as bancho.py: download is open to every Player.
12. BasilBot gains `!silence` and `!unsilence`.
13. No remote room control: `!mp in` and `!mp out` go; room commands only in the room's channel; `!mp help` anywhere,
    answered privately; `make`, `makeprivate`, `join` never in a room channel.
14. `banlist` renamed `listbans` (no command chains, owner 2026-12-02).
15. Capacity: 2 000 sessions; one load threshold; getscores its own concurrency cap; per-user allowances per privilege (item 24)
    only; bcrypt cost 10 with remembered checks; session times as bancho.py (10 s replaceable, 300 s expired); 32 open
    tournament rooms per account.
16. Slots are numbered 1 to 16 everywhere, the osu! wire excepted.
17. The rulesets are fixed per Basil version and ship with it as ordinary dependencies, trimmed to the thirteen
    assemblies the calculation loads (issue #5); no `Data/Rulesets/`, no ruleset management (replaces D39 to D41;
    done in commit `4d6c58d4a`).
18. In a tournament room the host keeps the osu! client's host controls; the `!mp` and API room commands are the
    referees'; `!mp clearhost` takes the host away.
19. A running round locks only gameplay (beatmap, mode, mods, freemod, team type, win condition, size) and the slots,
    teams included; name, password and privacy can change.
20. A Moderator passes the `Profiles` and `Accounts` locks and may send private messages past blocks and friends-only settings.
21. The `Rooms` lock stays and stops the opening of every room, of either kind, by anyone but `Tournament`. Developer sets the locks. A lock holds
    the users who act on themselves; whoever holds the privilege that manages the locked area is not held (a Moderator
    by `Profiles`, `Accounts` and `Beatmapsets`, `Tournament` by `Rooms`); `Owner` passes no lock by itself. `owner`, 2026-12-03
22. The console and `Tournament` hold the host's full management power in a normal room. `Tournament` reads every
    private tournament room and match. `owner`, 2026-12-03
23. Rank is a stored value, one integer from 0 per game mode (0 shows no rank, duplicates allowed), set by hand by
    `Moderator` or the console on any account but BasilBot's, and searchable (`rank:`, `mode:`). Name, country and
    avatar are changed by the account itself, by `Moderator` or by the console; on a staff account (BasilBot included)
    the actor also needs `Owner` (item 10). `owner`, 2026-12-03
25. BasilBot's account is made with every privilege, and its privileges can be changed afterwards like any account's
    (staff privileges by an Owner). It is the server's representative account, never an actor, so its privileges only
    decide how clients show it; a command typed to it runs with the typist's privileges. `owner`, 2026-12-03
24. Per-user allowances are set per privilege: each category (actions, reads, chat, uploads, streams) has one window,
    each privilege a count; an empty count takes the Player's, a count of 0 or less is unlimited, and an account gets
    the highest count among its privileges (unlimited wins). Player has every count. Defaults: Tournament four times
    Player's on every category, Moderator, Developer and Owner twice on actions and reads. The poll, sign-in,
    registration, concurrency and load limits stay server-wide. Replaces the Tournament multiplier. `owner`, 2026-12-03

## Documents to update

The documents below describe behaviour this page changes. Each must be brought in line, and must link here rather than
restate it.

| Document | What changes |
| --- | --- |
| `AGENTS.md` | Authority (two kinds of room, the API makes tournament rooms only, three branches), the SSE invariant (decision 7), no restriction, slot numbering. |
| `docs/for-agents/identity-privileges.md`, `docs/for-developers/privileges.md` | The privilege tree, "under authority", default privileges, no restriction. |
| `docs/for-developers/multiplayer.md` | Two kinds of room, RoomId and MatchId, password rules, referees, empty timeouts, slot numbering. |
| `docs/for-developers/sse.md` | One SSE route per live resource. |
| `docs/for-developers/chat.md`, `irc.md` | `#multiplayer` of normal rooms, tourney client read-only. |
| `docs/for-developers/osu-stable.md` | Direct and download, tourney sessions, spectating limits, session times. |
| `docs/for-developers/working-scopes.md` | `!silence`, normal rooms not recorded, no remote control. |
| `docs/for-developers/gateway.md` | The capacity target and the limits above. |

## Open questions

None at the time of writing. A question raised while tracing goes to `plans/review/release-1.0.md` as a finding.

## Related

* [`docs/for-developers/working-scopes.md`](for-developers/working-scopes.md): what is in and out of scope.
* [`docs/for-developers/multiplayer.md`](for-developers/multiplayer.md): the room model.
* [`plans/review/release-1.0.md`](../plans/review/release-1.0.md): the findings, each a deviation from this page.
