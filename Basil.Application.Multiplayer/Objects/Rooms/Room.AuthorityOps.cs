using System.Diagnostics;
using Basil.Application.Multiplayer.Objects.Events;
using Basil.Application.Sessions.Objects;
using Basil.Domain.Multiplayer.Room;
using Basil.Domain.Users;

namespace Basil.Application.Multiplayer.Objects.Rooms;

public sealed partial class Room
{
	internal RoomActionResult AddReferee(UserRecord actor, UserRecord user)
	{
		using (Enter())
		{
			var outcome = State.Members.AddReferee(State.Members.Of(user));
			if (outcome is RoomActionResult.Ok) Emit(new RoomRefereeAdded(this, actor, user));
			return outcome;
		}
	}

	internal RoomActionResult RemoveReferee(UserRecord actor, UserRecord user)
	{
		using (Enter())
		{
			var outcome = State.Members.RemoveReferee(State.Members.Of(user));
			if (outcome is RoomActionResult.Ok) Emit(new RoomRefereeRemoved(this, actor, user));
			return outcome;
		}
	}

	internal RoomActionResult SetHost(UserRecord actor, UserRecord? host)
	{
		using (Enter())
		{
			var session = host is null ? null : SessionOf(host);
			if (host is not null && session is null)
				return IsClosed ? RoomActionResult.RoomClosed : RoomActionResult.NotInRoom;

			var (outcome, changed) = State.Members.SetHost(host is null ? null : State.Members.Of(host));
			if (changed) Emit(new RoomHostChanged(this, actor, session));
			return outcome;
		}
	}

	/// <summary>Applies several changes to the people of the room as one: every change is checked first, and none is applied unless all are accepted.</summary>
	/// <returns>The outcome, and the index of the first refused change, or -1 when all were applied.</returns>
	internal (RoomTargetResult Outcome, int Failed) ApplyPeople(UserRecord actor,
		IReadOnlyList<ResolvedPeopleChange> changes)
	{
		using (Enter())
		{
			for (var index = 0; index < changes.Count; index++)
				if (CheckPeople(changes[index]) is var refusal and not RoomTargetResult.Ok)
					return (refusal, index);

			foreach (var change in changes) ApplyPeople(actor, change);
			return (RoomTargetResult.Ok, -1);
		}
	}

	private RoomTargetResult CheckPeople(ResolvedPeopleChange resolved)
	{
		var user = resolved.User;
		var member = user is null ? null : State.Members.Of(user);
		return resolved.Change.Action switch
		{
			RoomPeopleAction.Invite => resolved.Online is { } online
				? CheckInvite(online) switch
				{
					RoomInviteResult.RoomClosed => RoomTargetResult.RoomClosed,
					RoomInviteResult.TargetOffline => RoomTargetResult.TargetOffline,
					RoomInviteResult.AlreadyInRoom => RoomTargetResult.AlreadyInRoom,
					_ => RoomTargetResult.Ok
				}
				: RoomTargetResult.TargetOffline,
			RoomPeopleAction.SetHost => user is not null && SessionOf(user) is null
				? IsClosed ? RoomTargetResult.RoomClosed : RoomTargetResult.NotInRoom
				: RoomTargetResults.Of(State.Members.CheckSetHost(member)),
			RoomPeopleAction.ClearHost => RoomTargetResults.Of(State.Members.CheckSetHost(null)),
			RoomPeopleAction.Move => RoomTargetResults.Of(State.Slots.CheckMove(user!, resolved.Change.Slot)),
			RoomPeopleAction.SetTeam => RoomTargetResults.Of(State.Slots.CheckTeam(user!)),
			RoomPeopleAction.Kick => RoomTargetResults.Of(State.Members.CheckKick(member!)),
			RoomPeopleAction.Ban => RoomTargetResults.Of(State.Members.CheckBan(member!)),
			RoomPeopleAction.Unban => RoomTargetResults.Of(State.Members.CheckUnban(member!)),
			RoomPeopleAction.AddReferee => RoomTargetResults.Of(State.Members.CheckAddReferee(member!)),
			RoomPeopleAction.RemoveReferee => RoomTargetResults.Of(State.Members.CheckRemoveReferee(member!)),
			_ => throw new UnreachableException()
		};
	}

	private void ApplyPeople(UserRecord actor, ResolvedPeopleChange resolved)
	{
		var user = resolved.User;
		switch (resolved.Change.Action)
		{
			case RoomPeopleAction.Invite: Invite(actor, resolved.Online!); break;
			case RoomPeopleAction.SetHost: SetHost(actor, user); break;
			case RoomPeopleAction.ClearHost: SetHost(actor, null); break;
			case RoomPeopleAction.Move: MovePlayer(user!, resolved.Change.Slot); break;
			case RoomPeopleAction.SetTeam: SetTeam(user!, resolved.Change.Team!.Value); break;
			case RoomPeopleAction.Kick: Kick(actor, user!); break;
			case RoomPeopleAction.Ban: Ban(actor, user!); break;
			case RoomPeopleAction.Unban: Unban(user!); break;
			case RoomPeopleAction.AddReferee: AddReferee(actor, user!); break;
			case RoomPeopleAction.RemoveReferee: RemoveReferee(actor, user!); break;
		}
	}
}

/// <summary>A change to the people of a room with the user it names looked up.</summary>
/// <param name="Change">The change.</param>
/// <param name="User">The user the change is done to, or <see langword="null"/> for clearing the host.</param>
/// <param name="Online">The sessions of the user, for an invitation.</param>
internal sealed record ResolvedPeopleChange(RoomPeopleChange Change, UserRecord? User, UserSessions? Online);