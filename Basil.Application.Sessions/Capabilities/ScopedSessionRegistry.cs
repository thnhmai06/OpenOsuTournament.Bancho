using System.Text;
using Basil.Application.Sessions.Registry;
using Basil.Application.Shared.Privileges;
using Basil.Application.Sessions.Objects;
using Basil.Domain.Users;
using Basil.Shared.Structures.Cryptography;

namespace Basil.Application.Sessions.Capabilities;

public readonly struct ScopedSessionRegistry
{
	public Session Actor { get; }

	public UserPrivileges Privileges { get; }

	internal bool Lacks(UserPrivileges required)
	{
		return ScopedPrivileges.Lacks(Privileges, required);
	}

	private readonly AccountRegistration _registration;
	private readonly SessionContext _context;

	internal ScopedSessionRegistry(AccountRegistration registration, SessionContext context, Session actor)
	{
		Actor = actor;
		Privileges = actor.EffectivePrivileges(context.Clock.GetUtcNow());
		_registration = registration;
		_context = context;
	}

	public UserActionResult MayCreateAccount()
	{
		return Lacks(UserPrivileges.Owner) ? UserActionResult.Denied : UserActionResult.Ok;
	}

	public async Task<(UserRecord? User, UserActionResult Result)> CreateAccountAsync(UserData data,
		string password, UserPrivileges? privileges)
	{
		var granted = privileges ?? UserPrivilegesExtensions.Default;
		if (Lacks(UserPrivileges.Owner | granted))
			return (null, UserActionResult.Denied);
		if (!granted.Allows(UserPrivileges.Player))
			return (null, UserActionResult.PlayerRequired);
		if (!PasswordRules.IsValid(password))
			return (null, UserActionResult.PasswordTooShort);

		var (user, outcome) = await _registration.CreateAsync(data,
			new Md5Hash(Encoding.UTF8.GetBytes(password)), granted);
		return (user, outcome);
	}
}