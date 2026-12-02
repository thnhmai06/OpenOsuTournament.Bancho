using Basil.Domain.Users;

namespace Basil.Application.Shared.Settings;

[Flags]
public enum Locks : byte
{
	None = 0,

	Accounts = 1 << 0,

	Rooms = 1 << 1,

	Beatmapsets = 1 << 2,

	Profiles = 1 << 3
}

/// <summary>The rule of the server's locks: a lock holds everyone except an Owner.</summary>
public static class LocksExtensions
{
	/// <summary>Gets whether an area is locked against an actor: the lock is set and the actor is not an Owner, who passes every lock.</summary>
	/// <param name="locks">The locks that are set.</param>
	/// <param name="area">The area to check.</param>
	/// <param name="actor">The effective privileges of the actor.</param>
	public static bool LocksOut(this Locks locks, Locks area, UserPrivileges actor)
	{
		return locks.HasFlag(area) && !actor.Allows(UserPrivileges.Owner);
	}
}