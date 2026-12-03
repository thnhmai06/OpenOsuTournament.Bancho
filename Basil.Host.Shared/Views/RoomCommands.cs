using Basil.Application.Beatmaps.Messages;
using Basil.Application.Multiplayer.Messages;
using Basil.Application.Multiplayer.Objects;
using Basil.Application.Sessions.Registry;
using Basil.Application.Users;
using Basil.Application.Sessions.Objects;
using Basil.Domain.Beatmaps;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Room;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Host.Shared.Views;

/// <summary>The body that opens a tournament room.</summary>
/// <param name="Name">The name of the room.</param>
/// <param name="Password">The password players need to join; leave it out or empty for a random one.</param>
/// <param name="IsPrivate">Whether the room can be seen only by those who take part in it and by staff; false when left out.</param>
public sealed record CreateRoomRequest(string? Name, string? Password, bool? IsPrivate);

/// <summary>The body of a command that acts on one account.</summary>
/// <param name="User">The id of the account.</param>
public sealed record UserRequest(int User);

/// <summary>The body that moves a player to a slot.</summary>
/// <param name="User">The id of the player.</param>
/// <param name="Slot">The number of the slot, from 1 to 16.</param>
public sealed record MoveRequest(int User, int Slot);

/// <summary>The body that puts a player on a team.</summary>
/// <param name="User">The id of the player.</param>
/// <param name="Team">The team to put the player on.</param>
public sealed record TeamRequest(int User, GameTeam Team);

/// <summary>The body that sets how many slots players can use.</summary>
/// <param name="Size">The number of slots, from 2 to 16.</param>
public sealed record SizeRequest(int Size);

/// <summary>The body that sets how the players are grouped and how a round is won.</summary>
/// <param name="TeamType">How the players are grouped.</param>
/// <param name="WinCondition">What decides the winner; the room keeps its current one when left out.</param>
/// <param name="Size">The number of slots, from 2 to 16; the room keeps its current size when left out.</param>
public sealed record SetRequest(GameTeamType TeamType, GameWinCondition? WinCondition, int? Size);

/// <summary>The body that sets the beatmap of the room.</summary>
/// <param name="Beatmap">The id of the beatmap.</param>
/// <param name="Mode">The game mode to play it in; the mode of the beatmap when left out.</param>
public sealed record MapRequest(int Beatmap, GameMode? Mode);

/// <summary>The body that sets the mods of the room.</summary>
/// <param name="Mods">The mods every player plays with, or the mods a player may not choose from when free mods are on; the room keeps its current mods when left out.</param>
/// <param name="Freemod">Whether players choose their own mods; the room keeps its current choice when left out.</param>
public sealed record ModsRequest(GameMods? Mods, bool? Freemod);

/// <summary>The body of a command that waits before it acts.</summary>
/// <param name="Seconds">The seconds to wait, from 1 to 3600; the command acts at once, or after 30 seconds for a timer, when left out.</param>
public sealed record CountdownRequest(int? Seconds);

/// <summary>The body that sets the password of the room.</summary>
/// <param name="Password">The new password; empty gives the room a random one.</param>
public sealed record PasswordRequest(string? Password);

/// <summary>The body that sets the name of the room.</summary>
/// <param name="Name">The new name.</param>
public sealed record NameRequest(string? Name);

/// <summary>The body that sets whether the room is private.</summary>
/// <param name="Private">Whether only those who take part in the room and staff can see it.</param>
public sealed record PrivateRequest(bool Private);

public readonly record struct RoomCall(ISender Sender, Session Actor, Room Room)
{
	public async Task<Enum> Ask<TOutcome>(IRequest<TOutcome> request, CancellationToken ct)
		where TOutcome : struct, Enum
	{
		return await Sender.Send(request, ct);
	}
}

/// <summary>A command a room accepts: who may give it, what it reads, what it does and every way it can be refused.</summary>
/// <param name="Name">The name of the command, the last part of its route.</param>
/// <param name="Title">The title of the command in the API reference, as <c>Verb Resource</c>.</param>
/// <param name="Summary">What the command does, in one sentence.</param>
/// <param name="Roles">The roles that may give it.</param>
/// <param name="Body">The type of the body it reads, or <see langword="null"/> when it reads none.</param>
/// <param name="Refuses">The refusals of the room's rules the command can meet, value by value.</param>
/// <param name="Throws">The business errors the room's rules raise for the command.</param>
/// <param name="Run">Gives the command.</param>
/// <param name="AnswersPassword">Whether the answer carries the password of the room.</param>
public sealed record RoomCommand(
	string Name,
	string Title,
	string Summary,
	RoomPrivileges Roles,
	Type? Body,
	IReadOnlyList<Enum> Refuses,
	IReadOnlyList<Type> Throws,
	Func<RoomCall, object?, IServiceProvider, CancellationToken, Task<Enum>> Run,
	bool AnswersPassword = false);

public static class RoomCommands
{
	// What every command can meet: the caller may not give it, or the room closed after it was found.
	private static readonly Enum[] Any = [RoomActionResult.Denied, RoomActionResult.RoomClosed];

	// What a command on another account can meet before the room's rules: the account does not exist.
	private static readonly Enum[] OnAccount =
		[RoomTargetResult.Denied, RoomTargetResult.NotFound, RoomTargetResult.RoomClosed];

	private static readonly Type[] InvalidSettings = [typeof(InvalidRoomSettingsException)];

	public static IReadOnlyList<RoomCommand> All { get; } =
	[
		Command<object?>("close", "Close Room", "Close the room.", RoomPrivileges.Staff, [RoomActionResult.Denied],
			(r, _, _, ct) => r.Ask(new CloseRoom(r.Actor, r.Room), ct)),
		Command<object?>("lock", "Lock Room", "Lock the room so nobody else can join.", RoomPrivileges.Staff, Any,
			(r, _, _, ct) => r.Ask(new SetRoomLocked(r.Actor, r.Room, true), ct)),
		Command<object?>("unlock", "Unlock Room", "Unlock the room so players can join again.", RoomPrivileges.Staff, Any,
			(r, _, _, ct) => r.Ask(new SetRoomLocked(r.Actor, r.Room, false), ct)),
		Command<SizeRequest>("size", "Update Room Size", "Update the number of usable slots.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.InProgress],
			(r, b, _, ct) => r.Ask(new ConfigureRoom(r.Actor, r.Room, new RoomSettingsChange(Size: b.Size)), ct),
			InvalidSettings),
		Command<SetRequest>("set", "Update Room Format", "Update the team mode, the win condition and optionally the size.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.InProgress, RoomActionResult.TagNotAvailable],
			(r, b, _, ct) => r.Ask(new ConfigureRoom(r.Actor, r.Room, new RoomSettingsChange(TeamType: b.TeamType,
				WinCondition: b.WinCondition, Size: b.Size)), ct), InvalidSettings),
		Command<NameRequest>("name", "Update Room Name", "Update the name of the room.", RoomPrivileges.Staff, Any, (r, b, _, ct) =>
			r.Ask(new ConfigureRoom(r.Actor, r.Room, new RoomSettingsChange(b.Name ?? string.Empty)), ct), InvalidSettings),
		Command<PasswordRequest>("password", "Update Room Password", "Update the password of the room; empty gives it a new random one.", RoomPrivileges.Staff, Any,
			(r, b, _, ct) =>
				r.Ask(new ConfigureRoom(r.Actor, r.Room,
					new RoomSettingsChange(Password: b.Password ?? string.Empty)), ct), answersPassword: true),
		Command<PrivateRequest>("private", "Update Room Privacy", "Update whether the room is private.", RoomPrivileges.Staff, Any,
			(r, b, _, ct) => r.Ask(new ConfigureRoom(r.Actor, r.Room, new RoomSettingsChange(IsPrivate: b.Private)),
				ct)),
		Command<MapRequest>("map", "Update Room Beatmap", "Update the beatmap of the room.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.InProgress, RoomActionResult.NoBeatmap],
			(r, b, _, ct) => r.Ask(new SetRoomBeatmap(r.Actor, r.Room, b.Beatmap, b.Mode), ct), InvalidSettings),
		Command<ModsRequest>("mods", "Update Room Mods", "Update the mods of the room, or free mods.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.InProgress],
			(r, b, _, ct) => r.Ask(new ConfigureRoom(r.Actor, r.Room, RoomSettingsChange.OfMods(b.Mods, b.Freemod)), ct),
			[typeof(InvalidModsException)]),
		Command<MoveRequest>("move", "Move Room Player", "Move a player to a slot.", RoomPrivileges.Staff,
			[.. OnAccount, RoomTargetResult.InProgress, RoomTargetResult.NotInRoom, RoomTargetResult.SlotNotOpen],
			(r, b, _, ct) => r.Ask(new MovePlayer(r.Actor, r.Room, b.User, b.Slot), ct)),
		Command<TeamRequest>("team", "Update Room Player Team", "Update the team of a player.", RoomPrivileges.Staff,
			[.. OnAccount, RoomTargetResult.InProgress, RoomTargetResult.NoTeams, RoomTargetResult.NotInRoom],
			(r, b, _, ct) => r.Ask(new SetPlayerTeam(r.Actor, r.Room, b.User, b.Team), ct)),
		Command<UserRequest>("host", "Update Room Host", "Update the host of the room to a player.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.NotInRoom], (r, b, _, ct) => r.Ask(new SetRoomHost(r.Actor, r.Room, b.User), ct)),
		Command<object?>("clearhost", "Clear Room Host", "Remove the host of the room.", RoomPrivileges.Staff, Any,
			(r, _, _, ct) => r.Ask(new SetRoomHost(r.Actor, r.Room, null), ct)),
		Command<UserRequest>("kick", "Kick Room Player", "Remove a player from the room.", RoomPrivileges.Staff,
			[.. OnAccount, RoomTargetResult.IsManager, RoomTargetResult.NotInRoom],
			(r, b, _, ct) => r.Ask(new KickPlayer(r.Actor, r.Room, b.User), ct)),
		Command<UserRequest>("ban", "Ban Room Player", "Ban a player from the room.", RoomPrivileges.Staff,
			[.. OnAccount, RoomTargetResult.IsManager],
			(r, b, _, ct) => r.Ask(new BanPlayer(r.Actor, r.Room, b.User), ct)),
		Command<UserRequest>("unban", "Unban Room Player", "Remove the ban of a player.", RoomPrivileges.Staff,
			[.. OnAccount, RoomTargetResult.NotBanned],
			(r, b, _, ct) => r.Ask(new UnbanPlayer(r.Actor, r.Room, b.User), ct)),
		Command<UserRequest>("invite", "Invite Room Player", "Invite an online player to the room.", RoomPrivileges.Player | RoomPrivileges.Staff,
			[
				RoomActionResult.Denied, RoomInviteResult.Denied, RoomInviteResult.RoomClosed,
				RoomInviteResult.TargetOffline, RoomInviteResult.AlreadyInRoom, RoomInviteResult.Blocked
			], (r, b, _, ct) => r.Ask(new InvitePlayer(r.Actor, r.Room, b.User), ct)),
		Command<UserRequest>("addref", "Add Room Referee", "Add a player as a referee.", RoomPrivileges.Creator,
			[
				.. OnAccount, RoomTargetResult.Banned, RoomTargetResult.IsCreator, RoomTargetResult.AlreadyReferee,
				RoomTargetResult.TooManyReferees
			], (r, b, _, ct) => r.Ask(new AddReferee(r.Actor, r.Room, b.User), ct)),
		Command<UserRequest>("removeref", "Remove Room Referee", "Remove a referee of the room.", RoomPrivileges.Creator,
			[.. OnAccount, RoomTargetResult.NotReferee],
			(r, b, _, ct) => r.Ask(new RemoveReferee(r.Actor, r.Room, b.User), ct)),
		Command<CountdownRequest>("start", "Start Room Round", "Start the round, or start it after a countdown.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.InProgress, RoomActionResult.NoBeatmap], (r, b, _, ct) =>
				r.Ask(new StartRound(r.Actor, r.Room, b.Seconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null), ct),
			InvalidSettings),
		Command<CountdownRequest>("timer", "Start Room Countdown", "Start a countdown of 30 seconds or the given length.", RoomPrivileges.Staff, Any,
			(r, b, _, ct) => Countdown(r, b.Seconds, ct), InvalidSettings),
		Command<object?>("aborttimer", "Abort Room Countdown", "Abort the running countdown.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.NotInProgress],
			(r, _, _, ct) => r.Ask(new CancelRoomCountdown(r.Actor, r.Room), ct)),
		Command<object?>("abort", "Abort Room Round", "Abort the round in progress.", RoomPrivileges.Staff,
			[.. Any, RoomActionResult.NotInProgress],
			(r, _, _, ct) => r.Ask(new AbortRound(r.Actor, r.Room), ct))
	];

	/// <summary>The description of a command in the API reference: who may give it and what it answers.</summary>
	public static string Describe(RoomCommand command)
	{
		var who = command.Roles == RoomPrivileges.Creator
			? "Only the creator of the room can give it."
			: "Only the creator and the referees of the room can give it.";
		var answer = command.AnswersPassword
			? "The answer is the room as it is after the command, with its password."
			: "The answer is the room as it is after the command.";
		return $"{command.Summary} {who} A user with the Tournament privilege can give it in every tournament room. {answer}";
	}

	private static RoomCommand Command<TBody>(string name, string title, string summary, RoomPrivileges roles,
		Enum[] refuses,
		Func<RoomCall, TBody, IServiceProvider, CancellationToken, Task<Enum>> run, Type[]? throws = null,
		bool answersPassword = false)
	{
		return new RoomCommand(name, title, summary, roles, typeof(TBody) == typeof(object) ? null : typeof(TBody), refuses,
			throws ?? [], (room, body, services, ct) => run(room, (TBody)body!, services, ct), answersPassword);
	}

	private static Task<Enum> Countdown(RoomCall room, int? seconds, CancellationToken ct)
	{
		return room.Ask(
			new StartRoomCountdown(room.Actor, room.Room, seconds is { } s ? TimeSpan.FromSeconds(s) : null, false), ct);
	}

}