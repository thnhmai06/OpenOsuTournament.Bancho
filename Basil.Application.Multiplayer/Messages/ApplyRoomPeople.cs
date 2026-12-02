using Basil.Application.Multiplayer.Objects;
using Basil.Application.Sessions.Objects;
using Mediator;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Application.Multiplayer.Messages;

/// <summary>Applies several changes to the people of a room as one; the answer names the first refused change, or -1 when all were applied.</summary>
public sealed record ApplyRoomPeople(Session Actor, Room Room, IReadOnlyList<RoomPeopleChange> Changes)
	: IRequest<(RoomTargetResult Outcome, int Failed)>;
