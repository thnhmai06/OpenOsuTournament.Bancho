# Privileges

## Overview

An account's authority is its **privileges**: the flags enum `UserPrivileges` (`Player`, `Moderator`, `Supporter`,
`Owner`, `Developer`, `Tournament`). A privilege is stored on the account, granted by an owner, and is the only thing a
server action checks. There is no finer-grained privilege underneath it: an action is allowed because the actor holds the
privilege that owns it.

The values of the enum are the privilege bits the osu! (stable) client reports and receives, so the Domain type is also
the wire value. Nothing is derived, translated or configured in between.

## What each privilege allows

| Privilege | Allows |
|---|---|
| `Player` | Playing and chatting (public and private messages), creating and joining rooms, spectating, submitting scores, screenshots, browsing and downloading beatmapsets from the game client |
| `Supporter` | The osu! supporter perks the client shows; osu!tourney also needs it. Server features do not depend on it |
| `Tournament` | Managing tournament rooms and the people in them, viewing private tournament matches, opening tournament rooms, osu!tourney, viewing hidden beatmapsets. No power over accounts |
| `Moderator` | Acting on accounts under it (name, country, avatar, password, silence, sign-out, `Supporter`), reading sessions and login history, messaging anyone, announcements, chat channels, uploading, deleting, hiding, locking and setting the status of beatmapsets and viewing hidden ones, screenshots, the menu, banners, icon and FAQ, the people sections of the settings |
| `Developer` | The technical sections of the settings, diagnostics, reloading beatmaps and calculating the pp of stored scores. No power over people |
| `Owner` | Everything the console does: creating and deleting accounts, granting every privilege but `Player`, managing Moderators, Developers and Tournament staff |

Moderator, Developer and Tournament are three separate branches under Owner; none is under another. The tables of
who may do what are in [`user-stories.md`](../user-stories.md).

A check asks for the privilege that owns the action: `Lacks(UserPrivileges.Moderator)`. A check requires every bit it
asks for, and an empty requirement is always met. A refusal is the outcome `Denied`, nothing more.

## Granting

* A new account holds `UserPrivilegesExtensions.Default` (`Player | Supporter`) when the creator names none; the
  default is fixed, not a setting.
* `Player` is never removed: a set of privileges without it is refused (`PlayerRequired`).
* A Moderator (or Owner) grants or removes `Supporter` on an account under them. Any other bit needs `Owner`, who may
  grant every privilege. Creating an account gives only privileges the creator holds.
* Nothing implies another privilege (`Tournament` does not bring `Supporter`). An owner who must act on every account
  is granted every privilege.
* The first administrator is made by the operator with a console command; nobody receives a privilege for being first.

## Hierarchy

An action aimed at another account (silencing, setting privileges or password, closing sessions, deleting it)
requires the target to be **under** the actor (`UserAuthority.Covers`). An Owner covers every account that is not an
Owner. A Moderator covers an account that holds none of Moderator, Developer, Tournament and Owner. Developer,
Tournament, Supporter and Player cover nobody. Acting on oneself is exempt, except that nobody silences or unsilences
themselves.

## Silence

A moderator can silence an account until a moment. The end time is stored on the account (`SilencedEnd`), so nothing
needs a timer: the silence is over when the clock reaches it. While it lasts:

* the account cannot post chat messages, public or private;
* other users cannot send it private messages, and the sender is told that the recipient is silenced;
* its privileges, rooms, scores and uploads are unaffected.

The osu! client is told how many seconds the silence lasts when it signs in and when it is silenced. Silencing and
lifting a silence are recorded in the moderation log. BasilBot cannot be silenced. A silence needs `Moderator`, and the
hierarchy rule applies.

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
act for it, and its privileges only decide how a client shows it. Its record cannot be deleted, silenced, given
privileges or a password, or have its connections revoked; its public metadata may be edited. A BasilBot command acts
with the typist's privileges, never with the bot's.

## Invariants

* A server action is allowed by privileges and nothing else.
* A check requires every requested privilege.
* A silence stops chat only and ends by itself at its end time.
* Actions against another account require the target to be under the actor (`UserAuthority.Covers`). Changing a name, country, avatar or rank is the exception: the account itself, or a Moderator or Owner on any account except BasilBot (rank). BasilBot's and an Owner's name, country and avatar are changed only by an Owner (an Owner's also by itself) or the console.
* A moderation log is history, not an authorization source.
* Names are unique among live accounts after normalization; deletion is permanent.

## Related code

* [`UserPrivileges.cs`](../../Basil.Domain/Users/UserPrivileges.cs): the privilege flags, `Allows`, the default set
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
