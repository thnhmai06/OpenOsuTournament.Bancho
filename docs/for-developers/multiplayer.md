# Multiplayer and match reports

## Overview

A `Room` is the live multiplayer state. It owns its slots, current round, settings, authority, members; Chat keeps its room channel. A `MatchRecord` and its round and score records preserve history after the room closes. A match report is derived from match history; Basil does not keep a second mutable report.

This separation keeps current play state in one place while retaining the facts needed to understand completed matches.

The room has two halves with the same name. The Domain `Room` (`Basil.Domain.Multiplayer`) holds the rules of the room on its own: slots, settings, authority, rounds and bans, as synchronous methods that answer `RoomActionResult` and identify players by `UserRecord`. The Domain `Room` holds no lock; a room is closed when its match has `EndedAt`, and each operation returns the round progress it caused, so a kick, ban, leave, slot lock or reseat that empties the round reports it. Reasons that need the lobby, a connection or another room are Application enums, one per category of operation: `LobbyResult` (opening a room), `RoomJoinResult` (joining, taking a seat, observing), `RoomInviteResult` (inviting) and `RoomTargetResult` (kick, ban, unban, referees, host, moving a player, setting a team; it adds `NotFound` and `TargetOffline`, which the Domain never returns). The Application `Room` holds that state in `State` and keeps the live half: it takes the room's one lock, calls the rule, publishes the event inside the lock, starts the score-wait step when the progress says the round ended, and does the steps that touch other objects (sessions, lobby, the score-wait timer, the rejoin of a tournament room without its password). It keeps the map from each seated `UserRecord` to its live `StableSession`.

## The two kinds of room

A room is `Normal` or `Tournament` for its whole life (`RoomKind`, a Domain value fixed when the room opens). The difference is purpose, not only permission: a normal room is a temporary place to play together, a tournament room is the container of one managed, recorded match. The tables of [`docs/user-stories.md`](../user-stories.md) (the two kinds of room, NR-1 to NR-9, TR-1 to TR-14, room commands) are the specification; this page explains how the code holds them.

| | Normal room | Tournament room |
|---|---|---|
| Opened by | Any `Player`, from the osu! client (`RoomSource.Game`) | `Tournament`, with `!mp make`, `!mp makeprivate`, `POST /v1/rooms` or the console (`RoomSource.Api`) |
| Identity | `RoomId` only (`Room.WireId`) | `MatchId` for users (`Room.MatchId`), `RoomId` on the wire |
| Lobby | Listed | Never listed, never sent to lobby watchers |
| Password | Optional, set by the host | Always present; generated when none is given |
| Managers (`Room.Managers`) | The host | Referees and the creator; `Tournament` acts as the creator |
| Referees, creator role | None | Up to `RoomRules.MaxReferees` (8) referees |
| Match report | None (`Room.Match` is `null`) | Kept |
| When empty | Closed at once | Closed after 15 minutes |

**RoomId and MatchId.** `RoomId` is the small number of the osu! wire; it is reused after the room closes, so only the Stable host, the lobby's own bookkeeping, the dashboard and the logs use it. `MatchId` is the id of the stored match and never repeats; it names a tournament room on every surface a user sees (`#mp_<MatchId>`, `/v1/rooms/{MatchId}`, `/v1/matches/{MatchId}`, BasilBot). A normal room has no `MatchId`, is not found by `Lobby.Find(matchId)` and has no API, live view or tourney client. The channel of a normal room has an internal name (`#mp_r<RoomId>`) that only its people can read and that the IRC host never lists.

**Data and match.** Both kinds hold a `MatchData` (name, creator, start, end, privacy); only a tournament room holds a `MatchRecord`, whose value is that same object. The recorders of match events return at once when the room has no match.

**Password.** The Domain refuses an empty password for a tournament room (`InvalidRoomSettingsException`); the Application `Room` replaces an empty one with a random one (8 characters from `a-z0-9`) at opening and when a password change asks for none. Every join checks the password, in both kinds. `!mp join <MatchId>` (`ScopedRoomMembers.RejoinAsync`) re-enters a tournament room without it, and only for its creator, its referees and `Tournament`.

**Referees.** Only a tournament room has referees; `AddReferee` in a normal room answers `NotTournament`, a ninth referee `TooManyReferees`. Only the creator (and `Tournament`) changes the list.

**Privacy.** A normal room is never private; asking for it answers `NotTournament`. `makeprivate` and `!mp private on|off` hide a tournament room from Viewers; turning it on removes from the room channel every member who can no longer read it and ends their room streams.

**Opening limits.** `Locks.Rooms` stops the opening of every room, of either kind, except for `Tournament`, who passes the lock. A tournament room also needs `Tournament`, and an account may have at most `Rooms.MaxTournamentRoomsPerAccount` (default 32) open.

## Room behavior and authority

### Room-scoped actions

An action that depends on a caller starts from the room and the caller's real `Session`:

```csharp
var scopedRoom = room.ScopeTo(by);
```

`ScopedRoom` holds the room, the caller and the `RoomPrivileges` the caller holds for one request or command. Use its parts—`Slots`, `Rounds`, `Settings`, `Authority` and `Members`—rather than asking a service to perform a player's action. Do not retain a scope after the request: its authority is a snapshot.

Each operation returns the outcome enum of its kind (`RoomActionResult`, `RoomJoinResult`, `RoomTargetResult`) for ordinary outcomes such as success or missing authority. The caller does not pass privileges through each operation, and connection type alone never grants authority.

The `!mp` command entry point resolves the room and the typist's connection, then calls `room.ScopeTo(by)`; BasilBot only posts the replies.

### Creator, referee and host

These roles have different owners and lifetimes:

| Role | Held by | Authority |
|---|---|---|
| Creator | The user who opened a tournament room | Permanent room authority; may manage referees |
| Referee | A user added by the creator (tournament room) | Room-management authority until removed |
| Host | The seated osu! connection selected as host | In-client host controls; manages the room only in a normal room |

A tournament room has a creator, who is not in the referee list and ranks above referees; a normal room has no creator role and no referees. A room opened in game seats its opener as host. A room opened through the API or BasilBot seats the creator as host only when their game connection is online and not already in a room. A referee keeps authority when disconnected or unseated. There can be at most eight referees in addition to the creator.

Who manages a room is a Domain rule, `Room.Managers`: the host of a normal room, the referees and the creator of a tournament room. The console and an account with `Tournament` also hold the host's power in a normal room, joined or not (`ScopedRoom` derives it from the account's effective privileges, as it does creator power in tournament rooms); they do not become its host or a member, and Moderators and Owners gain nothing. Every room command (kick, ban, move, start, abort, timers, settings, privacy, room lock, host, close) requires it. In a tournament room the host keeps the osu! client's **host controls** (`ScopedRoomHostControls`): change settings, the room's mods, the password, slot locks, host transfer and start. They require the host or a manager, the Stable host sends them through their own messages (`HostStartRound`, `TransferHost`, `ChangeRoomPassword`, `ChangeRoomSettings`, `ToggleSlotLock`, `SetMods`) and the `!mp` and API commands never use them. The host of a tournament room cannot change its password from the client: only the creator, the referees and `Tournament` can (`!mp password`, the API). A referee who does not want the host to change the room takes the host away with `!mp clearhost`. Who may invite is one rule, `ScopedRoomMembers.RequireInvite`: anyone seated or managing a normal room, only the managers of a tournament room (a seated player of a tournament room is refused). The osu! packet, `!mp invite` and the API all send `InvitePlayer` and meet it, and the pre-check of `!mp invite` and of the API command (`MayCommandRoom`) asks the same room rule (`ScopedRoom.MayAct`), so it answers what the invite answers.

### Room roles and privileges

`RoomPrivileges` is the set of roles a user holds in one room. It is separate from the account privileges (`UserPrivileges`): the roles are derived per room, never stored, and no account privilege is derived from them. A role grants nothing by itself and implies no other role. Which roles may perform an action is decided by the capability that performs it (`ScopedRoom` and its parts), which succeeds when the caller holds at least one allowed role. A caller can hold several roles at once.

| Role | How it is held | Actions it may perform |
|---|---|---|
| `RoomPrivileges.Player` | An osu! connection occupies a slot | Invite users to a normal room (a tournament room's invite carries its password, so only its staff may invite) |
| `RoomPrivileges.Host` | The connection is the room's current host | The host controls; in a normal room every room command |
| `RoomPrivileges.Referee` | The caller's user is a referee and is not the creator | Every room command of a tournament room |
| `RoomPrivileges.Creator` | The caller's user is the creator | Everything a referee may do, and also manage referees |

The account's privileges then constrain what the scope holds:

* With effective `Tournament`, the scope holds `RoomPrivileges.Creator` in any tournament room, joined or not: managing every tournament room acts with the creator's authority. In a normal room `Tournament` gives no power and no view.
* Otherwise the account privileges must include `Player`; without it the scoped room holds no role.

This is why a creator or referee who has lost `Player` cannot manage a room, while a `Tournament` holder keeps multiplayer authority. A refusal for lack of an allowed role is the outcome `Denied`; it does not say which roles were missing.

### System-owned operations

Some room work has no user caller. The `Lobby` and the `Room` keep system operations such as releasing a connection from the rooms, removing a suspended member or referee, recovering unfinished matches (`Lobby`) and taking a submitted score for a round (`Room.ReceiveScore`). Their summaries say that the server itself calls them and that they need no privileges; they do not create a caller scope. Caller-authorized room behavior belongs to `ScopedRoom` and its parts.

## Membership, slots and settings

The room owns membership; Chat keeps its channel in step with the room's events. A join checks the caller's effective `Player` privilege, bans, whether the caller is already playing or observing, the password (in both kinds) and available slots. A successful player join also joins the room channel. When a same-user connection replaces a closed seat, the new join must pass its checks first; an open old connection prevents replacement.

There are 16 slot positions, numbered 1 through 16. Room size is the number of usable positions, from 2 through 16, not a limit on slot numbers: a player may occupy any slot. The room keeps enough unlocked empty slots for its configured size and locks the others. When a host leaves, the next seated player in slot order becomes host, and a room that has no host makes the next player who takes a seat its host. Locking a room (`!mp lock`) only freezes the slots: players cannot move to another slot or change team, but joining is unaffected, as in osu!.

A tournament room can be private; a normal room never is. A private match is hidden from Viewers, the public match lists and every lookup (a Viewer is answered as if it did not exist), and its history and
report can be viewed only by (a) a user who took part in it (a `PlayerJoined` event targets them), (b) its managers: the
creator and the referees that are still referees (a `RefAdded` event not followed by a `RefRemoved` for the same user), and
(c) a user with the effective privilege `Tournament` (`Tournament` includes it). A public match can be viewed by
everyone. Private never changes who can join: whoever has the invite link (room and password) can join, subject to the usual `Player` and ban rules. There is no invite-only mode, and an invitation only tells a user where the room is.

The view restriction covers everything the match owns: the match record, its rounds, its events, its report and the
relation that says which scores were played in which round. It does not cover independent resources the room only links
to: a score with its replay and leaderboards is read by its own id as before, and beatmaps and users stay as they are.
`Room.CanBeViewedBy` is the one rule for reading an open room (a public tournament room is seen by everyone; a private one, and a normal room, by those who take part in it; in a tournament room `Tournament` takes part; `Tournament` also reads every private tournament room and match, and a Moderator or Owner does not); `!mp settings`, IRC, the API and `ScopedLobby.CanViewAsync` all use it. The room channel follows it: a normal room's channel is read and written only by its people; a tournament room's channel is read by whoever may view the room and written by its players, referees, creator and `Tournament`, from any client, the tourney client included. `ScopedLobby.CanViewAsync` is the single gate for the match-owned data.

A match listing is narrowed to its asker with `MatchQuery.LimitTo(effective, viewer)`, and a single match is checked with
`ScopedLobby.CanViewAsync`; both apply the same rule (`IMatchRepository.IsVisibleToAsync` is the check for one match).

A tournament room is named by the id of its match on every surface: `#mp_{match id}`, `/v1/rooms/{match id}`, BasilBot and the console. The osu! client sees a smaller, reused number on its wire (`Room.WireId`), which only the Stable host maps. The room channel opens and closes with its room. A room's settings change as one validated operation. A running round locks what the round is played with (beatmap, mode, mods, freemods, team type, win condition and size) and the slots, teams included (`ChangeSlot`, `MovePlayer`, `ToggleTeam`, `SetTeam` and `LockSlot` answer `InProgress`); the name, password and privacy change during a round. Slots are numbered 1 to 16 everywhere; only the osu! wire numbers them from 0, and the Stable host converts there. Changing the team type to another one puts every seated player on the red team in a team mode (a player who joins a team mode also joins red; players then switch sides themselves), and setting the same team type again changes nothing. Changing mode removes mods that mode does not allow. Tag team types (`TagCoop`, `TagTeamVs`) exist only in osu!: asking for one in another mode is refused with `TagNotAvailable`, and a mode change away from osu! turns the tag type into the matching one without tags (`TagCoop` into `HeadToHead`, `TagTeamVs` into `TeamVs`). A player's own mods cannot change while the player is ready (`PlayerReady`). The room's password is never included in its events.

## Rounds and score association

A round is created when play starts. Rounds are numbered from 1 in start order; an aborted round keeps its number. The latest round remains available after it ends until another round starts.

Scores and rounds are two separate businesses. The score module stores every score the same way, solo or multiplayer, and publishes `ScoreSubmitted`; it knows nothing about rounds and the client names no room. When a round starts, the room snapshots the players who take part with the team of each slot. The round is decided by the win condition: score and ScoreV2 compare total score, accuracy compares accuracy, and combo compares max combo. Equal combo, or equal accuracy at 100%, goes to the higher total score, and the margin is then the total-score difference; a round is a draw exactly when its margin is nearly 0, so any other tie is a draw. A passed play ranks ahead of a failed one. In a team mode a team's value is the sum of the values (accuracy included) of its players who passed, so a failed player counts for nothing; the higher team wins, equal values are a draw, and a team whose players all failed loses to a team with a passed player. Only when no one passed on either team do the teams compare by the sum over all their plays; a team that is alone with scores wins by its passed value, or by its total value when no one on it passed. The lobby offers every `ScoreSubmitted` to the rooms; a room takes the score as the score of its latest round when its player takes part, the beatmap is the round's, the round is not yet decided or aborted, and the player has no score in it yet. A player who leaves before completing is struck off and no score is awaited from them; a player who completed and then left is still awaited. Taking a score publishes `RoomRoundScoreSubmitted`, which a handler stores as the relation between the score and the round.

A round is decided once, automatically, as soon as it has ended and every awaited player has a score, or after `ServerSettings.Multiplayer.Rounds.ScoreWait` (10 seconds by default) with the scores that came in (the wait is total, not per player). The round waits for every player to load, with no deadline while nobody has loaded. Once the first player has loaded, the others have `RoomRules.LoadTimeout` (60 seconds); players still not loaded then leave the round, the loaded ones are told that all players loaded, and the round ends when nobody is left playing. The room settles this when the next operation enters it. A round with no participants is not decided, and an aborted round is never decided. BasilBot announces the end of the round only when someone completed, then either that all scores arrived or the names of the players still missing, in the room channel. A room that closes while its round waits decides it at once. The decision (`RoundResult`) is stored when it is decided and restored as stored when the round is loaded, never decided again, so a later change of the rules leaves old decisions as they were. The report only reads the stored decision; it never decides and never writes.

## Countdown

The room countdown belongs to BasilBot, not to the room. A host (the `!mp start <seconds>` and `!mp timer` commands, or the API and console commands of the same name) asks for a countdown with `StartRoomCountdown` and cancels it with `CancelRoomCountdown`; both are answered by BasilBot. It needs the privilege to start rounds, which BasilBot asks the room about with `CheckRoundStart` for the connection that asked, so a countdown can be started by whoever may start a round and by nobody else. A room has at most one countdown; starting another replaces it and says how much of the old one was left.

BasilBot keeps the timer and announces the marks in the room channel: a timer announces 60, 30, 10 and 5 seconds, a countdown that starts a round announces 60, 30, 10, 5, 4, 3, 2 and 1 seconds, and a mark is announced only while it is shorter than the countdown. When a countdown that starts a round elapses, BasilBot sends the same `StartRound` message a person would, with the connection that started the countdown; if that connection is gone or no longer has the right, the countdown is cancelled with a message instead.

BasilBot listens to the room's events to cancel a pending countdown: the room closing, a round starting or being aborted, and, for a countdown that starts a round, a change of the beatmap, mode, mods, teams or win condition. The room knows nothing of countdowns: it only starts, aborts and decides rounds. No role is tied to countdowns.

```text
!mp start 30 / API start --StartRoomCountdown--> BasilBot (privilege check, timer)
                                                   | marks            -> room channel
                                                   | elapsed          --StartRound--> Room
Room events (closed, round started/aborted, settings changed) -------> BasilBot cancels
```

## Room lifecycle and concurrency

The lobby opens and closes rooms, keyed by the wire id. A normal room closes at once when its last player leaves. An empty tournament room remains open for 15 minutes; the lobby announces the scheduled close when it starts and five minutes before it, and a player joining cancels it. If the room becomes empty again, the delay starts over. Opening in game needs the opener's own osu! client (or refuses with `AlreadyInRoom`); opening through the API or BasilBot does not. The osu!tourney client and observers are a connection type, not a kind of room, and they never find a normal room.

The empty-room close is a background worker, not a timer of the lobby: the lobby records when a tournament room became empty and the worker asks it every 30 seconds to close the rooms that stayed empty for 15 minutes, and to announce the closing of those five minutes from it. The lobby's `CloseEmptyRooms` needs no privileges; the room closes as if it closed itself, with no user as actor. The per-account limit counts the open tournament rooms of the creator, with no exemption.

Room state is mutable and shared. Every transition that reads and then mutates is a synchronous method of `Room` (`Join`, `Kick`, `StartRound`, `Configure` and the rest) that takes the room's own lock, checks the state, changes it and publishes its events before releasing the lock; publishing only queues the event, so nothing is awaited under the lock. A closed room answers `RoomClosed`. `ScopedRoom` only checks the caller's privileges, does any asynchronous lookup that must come first, and calls the room's method. Never hold two room locks at once. Do not add another synchronization mechanism for room state.

A player is in at most one room. A room's own check cannot see another room's seating that is still under way, so the shell of a join claims the player through `Lobby.TryClaim` before calling the room and releases the claim afterwards; a second room that meets a claim answers `InAnotherRoom`.

## Invariants

* The creator, referees and host are separate roles; in a tournament room host status alone grants only the host controls, and in a normal room the host is the only manager.
* A room's kind never changes; `Tournament` has no power in a normal room.
* A tournament room always has a password and a match; a normal room has neither a match report nor a `MatchId`.
* Caller-authorized behavior is reached through `room.ScopeTo(by)` and uses effective privileges.
* A scoped room is short-lived; its role and room-privilege snapshot is for one request or command.
* Every room state transition that reads and mutates runs inside one method of `Room` under the room's lock.
* The 16 positions are numbered 1–16; room size controls usable positions, not the highest slot number.
* The next host is selected by slot order.
* Round numbers start at 1, and an aborted round keeps its number.
* The latest round remains available until the next one starts; a score is taken for it by the player, the beatmap and the round's state, never by the score module.
* A closed room's match history remains; a round's decision is stored when it is decided and reports read it.
* Performance points are display-only; they do not affect multiplayer rules or match winners.

## Related code

* [`Room.cs`](../../Basil.Application.Multiplayer/Objects/Rooms/Room.cs): live room and `ScopeTo`
* [`ScopedRoom.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoom.cs): caller, role and room-privilege scope
* [`ScopedRoomMembers.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomMembers.cs), [`ScopedRoomSlots.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomSlots.cs), [`ScopedRoomRounds.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomRounds.cs), [`ScopedRoomSettings.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomSettings.cs), [`ScopedRoomAuthority.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomAuthority.cs), [`ScopedRoomHostControls.cs`](../../Basil.Application.Multiplayer/Capabilities/Rooms/ScopedRoomHostControls.cs): caller-authorized room parts
* [`Lobby.cs`](../../Basil.Application.Multiplayer/Registry/Lobby.cs), [`Room.cs`](../../Basil.Application.Multiplayer/Objects/Rooms/Room.cs): system-owned room operations
* [`Room.cs`](../../Basil.Domain/Multiplayer/Room/Room.cs): the rules of the room on its own (the Domain half)
* [`RoomPrivileges.cs`](../../Basil.Domain/Multiplayer/Room/RoomPrivileges.cs): the room roles
* [`RoomKind.cs`](../../Basil.Domain/Multiplayer/Room/RoomKind.cs): the two kinds of room
* [`CheckRoundStart.cs`](../../Basil.Application.Multiplayer/Messages/CheckRoundStart.cs): asks whether a connection may start rounds, without starting one
* [`StartRoomCountdown.cs`](../../Basil.Application.Multiplayer/Messages/StartRoomCountdown.cs), [`CancelRoomCountdown.cs`](../../Basil.Application.Multiplayer/Messages/CancelRoomCountdown.cs): the countdown requests, answered by BasilBot
* [`RoomCountdowns.cs`](../../Basil.Infrastructure.Bot/Workers/RoomCountdowns.cs), [`RoomCountdown.cs`](../../Basil.Application.Bot/Objects/RoomCountdown.cs): the countdown timers and their marks
* [`Lobby.cs`](../../Basil.Application.Multiplayer/Registry/Lobby.cs), [`ScopedLobby.cs`](../../Basil.Application.Multiplayer/Capabilities/ScopedLobby.cs): lobby-owned lifetime and caller-scoped operations

## See also

* [`user-stories.md`](../user-stories.md): the specification of the two kinds of room

* [`chat.md`](chat.md): channel ownership and room chat
* [`privileges.md`](privileges.md): account privileges and room-manager privileges
* [`sse.md`](sse.md): live-stream design
* [`database.md`](database.md): match history persistence
