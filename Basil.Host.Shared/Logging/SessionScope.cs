using Basil.Application.Sessions.Objects;
using Basil.Domain.Sessions;
using Session = Basil.Application.Sessions.Objects.Session;
using Microsoft.Extensions.Logging;

namespace Basil.Host.Shared.Logging;

/// <summary>The log scope of a session.</summary>
public static class SessionScope
{
	private static readonly Func<ILogger, SessionType, long, int, IDisposable?> Scope =
		LoggerMessage.DefineScope<SessionType, long, int>("{Type} session {SessionId} of user {UserId}");

	extension(ILogger logger)
	{
		/// <summary>Marks every log line written until the scope is disposed with the session and its user.</summary>
		public IDisposable? BeginSessionScope(Session session)
		{
			return Scope(logger, session.Type, session.State.Record.Id, session.Record.Id);
		}
	}
}
