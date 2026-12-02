using Basil.Domain.Game;

namespace Basil.Application.Multiplayer.Objects;

/// <summary>What a change to the people of a room does.</summary>
public enum RoomPeopleAction : byte
{
	Invite,

	SetHost,

	ClearHost,

	Move,

	SetTeam,

	Kick,

	Ban,

	Unban,

	AddReferee,

	RemoveReferee
}

/// <summary>One change to the people of a room, asked for together with others so that all of them are applied or none.</summary>
/// <param name="Action">What to do.</param>
/// <param name="UserId">The user it is done to; none for clearing the host.</param>
/// <param name="Slot">The 1-based slot a user is moved to.</param>
/// <param name="Team">The team a user is put on.</param>
public sealed record RoomPeopleChange(RoomPeopleAction Action, int? UserId = null, int Slot = 0, GameTeam? Team = null);
