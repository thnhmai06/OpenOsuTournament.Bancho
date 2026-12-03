using Basil.Application.Servers.Objects;
using Basil.Application.Shared.Settings;

namespace Basil.Application.Servers.Capabilities;

public readonly struct ScopedServerSettings
{
	// The people sections of the settings (the stories' "Content and system" table): the account, profile and room
	// locks, the sign-in, registration and per-user allowance limits. Every other section is technical.
	private const Locks PeopleLocks = Locks.Accounts | Locks.Rooms | Locks.Profiles;

	private readonly ScopedServer _scoped;

	internal ScopedServerSettings(ScopedServer scoped)
	{
		_scoped = scoped;
	}

	public async Task<(ServerActionResult Result, ServerSettings? Settings)> GetAsync(
		CancellationToken ct = default)
	{
		return !_scoped.ManagesPeople && !_scoped.ManagesSystem
			? (ServerActionResult.Denied, null)
			: (ServerActionResult.Ok, await _scoped.Server.Settings.GetAsync(ct));
	}

	public async Task<(ServerActionResult Result, ServerSettings? Settings)> UpdateAsync(
		Func<ServerSettings, ServerSettings> change)
	{
		if (!_scoped.ManagesPeople && !_scoped.ManagesSystem)
			return (ServerActionResult.Denied, null);

		var scoped = _scoped;
		return await _scoped.Server.Settings.UpdateAsync(change, (current, changed) =>
			// Without the system side the technical sections stay as they are; without the people side, the people sections.
			(scoped.ManagesSystem || WithPeopleOf(changed, current) == current) &&
			(scoped.ManagesPeople || WithPeopleOf(changed, current) == changed));
	}

	/// <summary>The settings <paramref name="to" /> with the people sections of <paramref name="from" />.</summary>
	private static ServerSettings WithPeopleOf(ServerSettings to, ServerSettings from)
	{
		return to with
		{
			Locks = (to.Locks & ~PeopleLocks) | (from.Locks & PeopleLocks),
			RateLimits = to.RateLimits with
			{
				Login = from.RateLimits.Login,
				Registration = from.RateLimits.Registration,
				Windows = from.RateLimits.Windows,
				Allowances = from.RateLimits.Allowances
			}
		};
	}
}