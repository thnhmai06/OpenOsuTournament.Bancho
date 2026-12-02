using Basil.Application.Shared.Actors;
using Basil.Domain.Beatmaps;
using Basil.Domain.Game;
using Basil.Domain.Scores;
using Basil.Shared.Structures.Cryptography;
using Mediator;

namespace Basil.Application.Scores.Messages;

/// <summary>Asks for the leaderboard of a beatmap as <paramref name="Actor"/> sees it; <paramref name="Mods"/> matters only for <see cref="LeaderboardType.Mods"/>.</summary>
public sealed record GetLeaderboard(IActor Actor, Md5Hash BeatmapHash, GameMode Mode, GameMods Mods, LeaderboardType Type)
	: IRequest<Leaderboard?>;

/// <summary>The leaderboard of a beatmap; <see cref="HasLeaderboard"/> is false when the beatmap's status lists none, and then there are no entries.</summary>
public sealed record Leaderboard(BeatmapRecord Beatmap, IReadOnlyList<LeaderboardEntry> Entries)
{
	/// <summary>True when scores on the beatmap are listed.</summary>
	public bool HasLeaderboard => Beatmap.Beatmapset.Status.HasLeaderboard();
}

public sealed record LeaderboardEntry(ScoreRecord Score, string PlayerName);