# Privileges

## Overview

An account's authority is its **privileges**: the flags enum `UserPrivileges` (`Player`, `Moderator`, `Supporter`,
`Owner`, `Developer`, `Tournament`). A privilege is stored on the account, granted by an Owner, and is the only thing a
server action checks. There is no finer-grained privilege underneath it: an action is allowed because the actor holds the
privilege that owns it. Privileges are independent bits: each action belongs to exactly one, nothing implies another,
and an account that should do several things holds several privileges.

The values of the enum are the privilege bits the osu! (stable) client reports and receives, so the Domain type is also
the wire value. Nothing is derived, translated or configured in between.

## What each privilege allows

| Privilege | Allows |
|---|---|
| `Player` | Playing and chatting (public and private messages), creating and joining rooms, spectating, submitting scores, screenshots, browsing and downloading beatmapsets from the game client |
| `Supporter` | The osu! supporter perks the client shows; osu!tourney also needs it. Server features do not depend on it |
| `Tournament` | Managing tournament rooms and the people in them, the host's power in every normal room, viewing private tournament rooms and matches, opening rooms past the `Rooms` lock, opening tournament rooms, osu!tourney, viewing hidden beatmapsets. No power over accounts |
| `Moderator` | Creating, deleting and acting on accounts (name, country, avatar, rank, password, silence, sign-out, `Supporter`), reading sessions and login history, listing deleted accounts, messaging anyone, announcements, chat channels, uploading, deleting, hiding, locking and setting the status of beatmapsets and viewing hidden ones, screenshots, the menu, banners, icon and FAQ; passes the `Accounts`, `Profiles` and `Beatmapsets` locks |
| `Developer` | Every section of the settings and the locks, diagnostics, reloading beatmaps, calculating the pp of stored scores, shutdown and restart. No power over people |
| `Owner` | Granting and removing `Moderator`, `Developer`, `Tournament` and `Owner`, on any account, Owners included; and, besides the privilege of the action, acting on another staff account. Nothing else, and it passes no lock |

A **staff account** is one that holds `Moderator`, `Developer`, `Tournament` or `Owner`. The tables of who may do what
are in [`user-stories.md`](../user-stories.md).

A check asks for the privilege that owns the action: `Lacks(UserPrivileges.Moderator)`. A check requires every bit it
asks for, and an empty requirement is always met. A refusal is the outcome `Denied`, nothing more.

## Granting

* A new account holds `UserPrivilegesExtensions.Default` (`Player | Supporter`) when the creator names none; the
  default is fixed, not a setting.
* `Player` is never removed: a set of privileges without it is refused (`PlayerRequired`).
* A Moderator grants or removes `Supporter`. Granting or removing a staff privilege needs `Owner`, on any account.
  Creating an account needs `Moderator`, and a staff privilege at creation needs `Owner` besides.
* Nothing implies another privilege (`Tournament` does not bring `Supporter`, `Owner` brings nothing). An account that
  must do everything is granted every privilege.
* The first administrator is made by the operator with a console command; nobody receives a privilege for being first.

## Hierarchy

An action aimed at another account (silencing, setting privileges or password, closing sessions, deleting it) needs the
privilege of the action and, when the target is a staff account, `Owner` as well (`UserAuthority.Covers`): a target that
holds no staff privilege is covered by everyone, a staff target only by an actor that holds `Owner`, Owners included.
Acting on oneself is exempt, except that nobody silences or unsilences themselves.

## Silence

A moderator can silence an account until a moment. The end time is stored on the account (`SilencedEnd`), so nothing
needs a timer: the silence is over when the clock reaches it. While it lasts:

* the account cannot post chat messages, public or private;
* other users cannot send it private messages, and the sender is told that the recipient is silenced;
* its privileges, rooms, scores and uploads are unaffected.

The osu! client is told how many seconds the silence lasts when it signs in and when it is silenced. Silencing and
lifting a silence are recorded in the moderation log. BasilBot cannot be silenced. A silence needs `Moderator`, and the
staff rule applies.

## Limits that yield to higher privileges

A limit one user sets on another (a block, friends-only messages) does not bind someone who holds the matching
privilege: `Moderator` bypasses blocks and friends-only private messages, and `Tournament` bypasses private-room
invitations.

## Moderation history

Moderation actions append history with the action, actor, target, reason and timestamp: silences, lifted silences,
notes, login-history views, session closures and password changes. The log explains past actions; it never grants or
removes a privilege.

## Account identity and BasilBot

A name is unique among live accounts after normalization: matching is case-insensitive, and a space is equivalent to an
underscore. Deletion is permanent; a deleted account is not restored, its id is not reused, and its name becomes
available again.

BasilBot is the server's fixed user (id 1), the voice the server speaks with, not an actor: nobody can sign in as it or
act for it, and its privileges only decide how a client shows it. It holds every privilege when its account is created,
and they can be changed like any account's: while it holds a staff privilege it is a staff account, so changing its name,
country, avatar or privileges needs `Owner` besides the privilege of the action. Its record cannot be deleted,
silenced or given a password, have its rank set or its connections revoked. A BasilBot command acts with the typist's
privileges, never with the bot's.

## Invariants

* A server action is allowed by privileges and nothing else.
* A check requires every requested privilege.
* A silence stops chat only and ends by itself at its end time.
* Actions against another account need the privilege of the action, and `Owner` besides when the target is a staff account (`UserAuthority.Covers`). Acting on oneself is exempt.
* Owner passes no lock and owns no action but the granting of staff privileges; a lock is passed by the privilege that manages its area (`Moderator`: `Accounts`, `Profiles`, `Beatmapsets`; `Tournament`: `Rooms`).
* A moderation log is history, not an authorization source.
* Names are unique among live accounts after normalization; deletion is permanent.

## Related code

* [`UserPrivileges.cs`](../../Basil.Domain/Users/UserPrivileges.cs): the privilege flags, `Allows`, the default and staff sets
* [`UserAuthority.cs`](../../Basil.Domain/Users/UserAuthority.cs): the staff-target rule
* [`Locks.cs`](../../Basil.Application.Shared/Settings/Locks.cs): which privilege passes which lock
* [`UserRecord.cs`](../../Basil.Domain/Users/UserRecord.cs): the account data, its privileges and `SilencedEnd`
* [`ScopedUser.cs`](../../Basil.Application.Users/Capabilities/ScopedUser.cs),
  [`ScopedUserSilence.cs`](../../Basil.Application.Users/Capabilities/ScopedUserSilence.cs),
  [`ScopedUserPrivileges.cs`](../../Basil.Application.Users/Capabilities/ScopedUserPrivileges.cs): account actions
* [`UserSilence.cs`](../../Basil.Application.Users/Objects/UserSilence.cs): the silence of an account
* [`UserActionResult.cs`](../../Basil.Domain/Users/UserActionResult.cs): account-operation outcomes

## See also

* [`multiplayer.md`](multiplayer.md): room authority and the `Tournament` privilege
* [`chat.md`](chat.md): channel access, blocks and silences
* [`authentication.md`](../for-client/osu-stable/authentication.md): client authentication
* [`working-scopes.md`](working-scopes.md): supported and excluded account features
