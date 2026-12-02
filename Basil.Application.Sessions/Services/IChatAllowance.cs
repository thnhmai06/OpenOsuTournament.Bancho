using Basil.Application.Sessions.Objects;

namespace Basil.Application.Sessions.Services;

/// <summary>Takes chat messages out of a user's allowance of chat messages.</summary>
public interface IChatAllowance
{
	/// <summary>Counts one more chat message against the user of a session.</summary>
	/// <param name="session">The session that sent it.</param>
	/// <returns><see langword="false"/> when the user has used up the allowance.</returns>
	bool TryTake(Session session);
}
