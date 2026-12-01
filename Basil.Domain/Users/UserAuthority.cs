namespace Basil.Domain.Users;

/// <summary>The rule that decides which accounts are under which: Moderator, Developer and Tournament are separate branches below Owner.</summary>
public static class UserAuthority
{
	private const UserPrivileges Branches = UserPrivileges.Moderator | UserPrivileges.Developer |
	                                        UserPrivileges.Tournament | UserPrivileges.Owner;

	/// <summary>Checks whether an account that holds the target privileges is under an account that holds the actor privileges.</summary>
	/// <param name="actor">The privileges of the account that acts.</param>
	/// <param name="target">The privileges of the account acted on.</param>
	/// <returns><see langword="true" /> when an Owner acts on a non-Owner, or a Moderator acts on an account that holds none of Moderator, Developer, Tournament and Owner; every other holder covers nobody.</returns>
	public static bool Covers(UserPrivileges actor, UserPrivileges target)
	{
		if (actor.Allows(UserPrivileges.Owner)) return !target.Allows(UserPrivileges.Owner);
		if (actor.Allows(UserPrivileges.Moderator)) return (target & Branches) == 0;
		return false;
	}
}
