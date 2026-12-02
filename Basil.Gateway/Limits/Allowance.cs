namespace Basil.Gateway.Limits;

/// <summary>A per-user allowance: the count of requests a user, or for the poll a session, may make in a window.</summary>
public enum Allowance : byte
{
	/// <summary>The poll of one open osu! client, counted per session and never multiplied.</summary>
	Poll,

	/// <summary>Gameplay, rooms, accounts and every change through the HTTP API.</summary>
	Actions,

	/// <summary>Listings, searches and leaderboards.</summary>
	Reads,

	/// <summary>Uploads.</summary>
	Uploads,

	/// <summary>Live streams opened.</summary>
	Streams
}