using Basil.Application.Multiplayer.Objects;
using Basil.Application.Multiplayer.Objects.Rooms;
using Basil.Application.Users;
using Basil.Application.Sessions.Objects;
using Basil.Domain.Multiplayer.Room;
using User = Basil.Application.Users.Objects.User;

namespace Basil.Application.Multiplayer.Capabilities.Rooms;

public readonly struct ScopedRoomMembers
{
	private readonly ScopedRoom _scoped;

	internal ScopedRoomMembers(ScopedRoom scoped)
	{
		_scoped = scoped;
	}

	public Task<RoomJoinResult> JoinAsync(string password)
	{
		return Task.FromResult(_scoped.Actor is StableSession actor
			? _scoped.RequireJoin() is null
				? _scoped.Room.JoinClaiming(actor, password, false)
				: RoomJoinResult.Denied
			: RoomJoinResult.NotInRoom);
	}

	/// <summary>Takes the caller back into a tournament room without its password; only its creator and referees may, and a normal room cannot be rejoined this way.</summary>
	public Task<RoomJoinResult> RejoinAsync()
	{
		return Task.FromResult(_scoped.Actor is StableSession actor
			? _scoped.RequireJoin() is null && _scoped.Room.Kind is RoomKind.Tournament &&
			  _scoped.Require(RoomPrivileges.Moderators) is null
				? _scoped.Room.JoinClaiming(actor, string.Empty, true)
				: RoomJoinResult.Denied
			: RoomJoinResult.NotInRoom);
	}

	public Task<RoomActionResult> LeaveAsync()
	{
		return Task.FromResult(_scoped.Actor is StableSession actor
			? _scoped.Room.Leave(actor)
			: RoomActionResult.NotInRoom);
	}

	public async Task<RoomTargetResult> KickAsync(int playerId)
	{
		if (_scoped.Require(_scoped.Managers) is not null) return RoomTargetResult.Denied;
		return await _scoped.Room.Context.Users.FindAsync(playerId) is { } record
			? RoomTargetResults.Of(_scoped.Room.Kick(_scoped.Actor.Record, record))
			: RoomTargetResult.NotFound;
	}

	public async Task<RoomTargetResult> BanAsync(int playerId)
	{
		if (_scoped.Require(_scoped.Managers) is not null) return RoomTargetResult.Denied;
		return await _scoped.Room.Context.Users.FindAsync(playerId) is { } record
			? RoomTargetResults.Of(_scoped.Room.Ban(_scoped.Actor.Record, record))
			: RoomTargetResult.NotFound;
	}

	public async Task<RoomTargetResult> UnbanAsync(int playerId)
	{
		if (_scoped.Require(_scoped.Managers) is not null) return RoomTargetResult.Denied;
		return await _scoped.Room.Context.Users.FindAsync(playerId) is { } record
			? RoomTargetResults.Of(_scoped.Room.Unban(record))
			: RoomTargetResult.NotFound;
	}

	public RoomInviteResult? RequireInvite()
	{
		return _scoped.Require(RoomPrivileges.Player | _scoped.Managers) is null
			? null
			: RoomInviteResult.Denied;
	}

	public async Task<RoomInviteResult> InviteAsync(UserSessions? target)
	{
		if (RequireInvite() is { } refusal) return refusal;
		if (target is not { IsOnline: true }) return RoomInviteResult.TargetOffline;
		if (!_scoped.ManagesAnyRoom &&
		    await _scoped.Room.Context.Users.BlocksAsync(target.Record, _scoped.Actor.Record))
			return RoomInviteResult.Blocked;

		return _scoped.Room.Invite(_scoped.Actor.Record, target);
	}

	/// <summary>Applies several changes to the people of the room as one, each by the rules of its own command; none is applied unless all are accepted.</summary>
	/// <param name="changes">The changes, in the order they were asked for.</param>
	/// <param name="onlineOf">Finds the sessions of an online account, for invitations.</param>
	/// <returns>The outcome, and the index of the first refused change, or -1 when all were applied.</returns>
	public async Task<(RoomTargetResult Outcome, int Failed)> ApplyPeopleAsync(IReadOnlyList<RoomPeopleChange> changes,
		Func<int, UserSessions?> onlineOf)
	{
		for (var index = 0; index < changes.Count; index++)
			if (RequirePeople(changes[index]) is not null)
				return (RoomTargetResult.Denied, index);

		var resolved = new List<ResolvedPeopleChange>();
		for (var index = 0; index < changes.Count; index++)
		{
			var change = changes[index];
			if (change.UserId is not { } id)
			{
				resolved.Add(new ResolvedPeopleChange(change, null, null));
				continue;
			}

			if (await _scoped.Room.Context.Users.FindAsync(id) is not { } record) return (RoomTargetResult.NotFound, index);

			UserSessions? online = null;
			if (change.Action is RoomPeopleAction.Invite)
			{
				online = onlineOf(id);
				if (online is not { IsOnline: true }) return (RoomTargetResult.TargetOffline, index);
				if (!_scoped.ManagesAnyRoom &&
				    await _scoped.Room.Context.Users.BlocksAsync(online.Record, _scoped.Actor.Record))
					return (RoomTargetResult.Blocked, index);
			}

			resolved.Add(new ResolvedPeopleChange(change, record, online));
		}

		return _scoped.Room.ApplyPeople(_scoped.Actor.Record, resolved);
	}

	private RoomActionResult? RequirePeople(RoomPeopleChange change)
	{
		return change.Action switch
		{
			RoomPeopleAction.Invite => _scoped.Require(RoomPrivileges.Player | _scoped.Managers),
			RoomPeopleAction.AddReferee or RoomPeopleAction.RemoveReferee => _scoped.Require(_scoped.Managers) ??
				(_scoped.Room.Kind is RoomKind.Tournament ? _scoped.Require(RoomPrivileges.Creator) : null),
			_ => _scoped.Require(_scoped.Managers)
		};
	}

	public RoomJoinResult CheckObserver()
	{
		if (_scoped.Actor is not TourneySession) return RoomJoinResult.NotObserver;

		// A tourney client never finds a normal room.
		return _scoped.Room.Kind is RoomKind.Tournament ? RoomJoinResult.Ok : RoomJoinResult.Denied;
	}

	public Task<RoomJoinResult> ObserverJoinAsync()
	{
		return Task.FromResult(CheckObserver() is RoomJoinResult.Ok
			? _scoped.Room.ObserverJoin((TourneySession)_scoped.Actor)
			: CheckObserver());
	}

	public Task<RoomJoinResult> ObserverLeaveAsync()
	{
		return Task.FromResult(_scoped.Actor is TourneySession actor
			? _scoped.Room.ObserverLeave(actor)
			: RoomJoinResult.NotObserver);
	}
}