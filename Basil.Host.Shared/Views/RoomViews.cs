using Basil.Domain.Chat;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Report.Matches;
using Basil.Domain.Multiplayer.Room;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Host.Shared.Views;

public sealed record SlotView(
	int Index,
	bool Locked,
	RoomSlotStatus? Status,
	GameTeam? Team,
	GameMods? Mods,
	UserRef? Player,
	bool IsHost);

public sealed record RoomView(
	int Id,
	string Name,
	bool IsPrivate,
	bool HasPassword,
	bool Locked,
	bool InProgress,
	UserRef Creator,
	UserRef? Host,
	IReadOnlyList<UserRef> Referees,
	IReadOnlyList<UserRef> Bans,
	int? BeatmapId,
	GameMode Mode,
	GameMods Mods,
	bool Freemods,
	GameTeamType TeamType,
	GameWinCondition WinCondition,
	IReadOnlyList<SlotView> Slots)
{
	public static RoomView Of(Room room)
	{
		var host = room.State.Members.Host?.Record;
		var settings = room.Settings.MatchSettings;
		return new RoomView(room.MatchId!.Value, room.Settings.Name, room.Settings.IsPrivate,
			room.Settings.Password.Length > 0, room.Slots.Locked, room.Rounds.InProgress,
			UserRef.Of(room.Creator),
			host is null ? null : UserRef.Of(host), [.. room.Referees.Select(UserRef.Of)],
			[.. room.Members.Banned.Select(UserRef.Of)], room.Settings.Beatmap?.Id, settings.Mode,
			settings.Mods,
			settings.Freemods, settings.TeamType, settings.WinCondition,
			[
				.. room.Slots.Select(slot => new SlotView(slot.Index, slot.Locked, slot.Status, slot.Team,
					slot.Mods, slot.Player is null ? null : UserRef.Of(slot.Player),
					host is not null && host.Equals(slot.Player)))
			]);
	}
}

/// <summary>The answer to opening a tournament room: the room, the password it was given, the link that lets people in with it and the name of its chat channel.</summary>
public sealed record CreatedRoomView(RoomView Room, string Password, string InviteLink, string Channel)
{
	public static CreatedRoomView Of(Room room)
	{
		return new CreatedRoomView(RoomView.Of(room), room.Settings.Password,
			$"osump://{room.WireId}/{room.Settings.Password}", RoomChannelRules.NameFor(room.MatchId!.Value));
	}
}

/// <summary>The answer to changing a room's password: the room and the password it has now.</summary>
public sealed record RoomPasswordView(RoomView Room, string Password)
{
	public static RoomPasswordView Of(Room room)
	{
		return new RoomPasswordView(RoomView.Of(room), room.Settings.Password);
	}
}

public sealed record MatchView(
	int Id,
	string Name,
	bool IsPrivate,
	DateTimeOffset StartedAt,
	DateTimeOffset? EndedAt,
	UserRef Creator)
{
	public static MatchView Of(MatchRecord match)
	{
		return new MatchView(match.Id, match.Value.Name, match.Value.IsPrivate, match.Value.StartedAt,
			match.Value.EndedAt, UserRef.Of(match.Value.Creator));
	}
}