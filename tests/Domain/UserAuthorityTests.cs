using Basil.Domain.Users;

namespace Basil.Domain.Tests;

public sealed class UserAuthorityTests
{
	// docs/user-stories.md, "Authority over users": an Owner has authority over every account that is not an Owner.
	[Fact]
	[Trait("Technique", "DT")]
	public void Owner_CoversModerator()
	{
		UserAuthority.Covers(UserPrivileges.Owner | UserPrivileges.Player,
			UserPrivileges.Moderator | UserPrivileges.Player).Should().BeTrue();
	}
}
