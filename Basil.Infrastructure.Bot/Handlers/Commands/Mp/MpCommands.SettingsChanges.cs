using Basil.Application.Bot.Commands;
using Basil.Application.Bot.Replies;
using Basil.Application.Shared.Replies;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Room;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Infrastructure.Bot.Handlers.Commands.Mp;

internal sealed partial class MpCommands
{
	// ── tiers 1 to 3: what changes the room's settings ───────────────────────────────────

	/// <summary>Reads a command of the first three tiers into the change it asks for, saying why when it is malformed.</summary>
	private async Task<SettingsStep?> PrepareSettingsAsync(CommandContext context, Room room, string subcommand,
		IReadOnlyList<string> args, CancellationToken ct)
	{
		return subcommand switch
		{
			"lock" => Locking(context, subcommand, true, ct),
			"unlock" => Locking(context, subcommand, false, ct),
			"private" => await PreparePrivateAsync(context, room, args, ct),
			"size" => await PrepareSizeAsync(context, args, ct),
			"name" => await PrepareNameAsync(context, args, ct),
			"password" => PreparePassword(context, room, args, ct),
			"set" => await PrepareSetAsync(context, room, args, ct),
			"map" => await PrepareMapAsync(context, args, ct),
			_ => await PrepareModsAsync(context, room, args, ct)
		};
	}

	private static SettingsStep Locking(CommandContext context, string subcommand, bool locked, CancellationToken ct)
	{
		return new SettingsStep(subcommand, new RoomSettingsChange(), locked,
			_ => context.Reply(locked ? BotReply.MpLockedMatch : BotReply.MpUnlockedMatch, ct));
	}

	private static async Task<SettingsStep?> PreparePrivateAsync(CommandContext context, Room room,
		IReadOnlyList<string> args, CancellationToken ct)
	{
		if (args.Count == 0)
			return new SettingsStep("private", new RoomSettingsChange(), null,
				_ => context.Reply(BotReply.MpMatchIsPrivateNow,
					new { privacy = room.Settings.IsPrivate ? "private" : "public" }, ct));

		if (args[0] is not ("0" or "1"))
		{
			await context.Reply(BotReply.MpPrivateUsage, ct);
			return null;
		}

		var isPrivate = args[0] == "1";
		return new SettingsStep("private", new RoomSettingsChange(IsPrivate: isPrivate), null,
			_ => context.Reply(isPrivate ? BotReply.MpMatchNowPrivate : BotReply.MpMatchNowPublic, ct));
	}

	private static async Task<SettingsStep?> PrepareSizeAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count < 1 || !int.TryParse(args[0], out var size))
		{
			await context.Reply(BotReply.MpSizeUsage, ct);
			return null;
		}

		if (size is < RoomRules.MinPlayers or > RoomRules.MaxPlayers)
		{
			await context.Reply(BotReply.MpSizeOutOfRange,
				new { min = RoomRules.MinPlayers, max = RoomRules.MaxPlayers }, ct);
			return null;
		}

		return new SettingsStep("size", new RoomSettingsChange(Size: size), null,
			_ => context.Reply(BotReply.MpChangedMatchSize, new { size }, ct));
	}

	private static async Task<SettingsStep?> PrepareNameAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count < 1)
		{
			await context.Reply(BotReply.MpNameUsage, ct);
			return null;
		}

		var name = string.Join(' ', args);
		return new SettingsStep("name", new RoomSettingsChange(name), null,
			_ => context.Reply(BotReply.MpRoomNameUpdated, new { name }, ct));
	}

	private static SettingsStep PreparePassword(CommandContext context, Room room, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		var password = args.Count == 0 ? string.Empty : string.Join(' ', args);
		return new SettingsStep("password", new RoomSettingsChange(Password: password), null, async _ =>
		{
			if (room.Kind is RoomKind.Tournament)
			{
				await context.Reply(BotReply.MpChangedMatchPassword, ct);
				// The channel may be read by viewers: a generated password goes to the typist alone.
				if (args.Count == 0)
					await context.SayPrivately(
						context.Replies.Text(BotReply.MpPasswordNow, new { password = room.Settings.Password }), ct);
				return;
			}

			await context.Reply(args.Count == 0 ? BotReply.MpRemovedMatchPassword : BotReply.MpChangedMatchPassword, ct);
		});
	}

	private static async Task<SettingsStep?> PrepareSetAsync(CommandContext context, Room room,
		IReadOnlyList<string> args, CancellationToken ct)
	{
		if (!TryParseSetArguments(args, out var teamValue, out var winCondition, out var size))
		{
			await context.Reply(BotReply.MpSetUsage, ct);
			return null;
		}

		var change = new RoomSettingsChange(TeamType: (GameTeamType)teamValue, WinCondition: winCondition, Size: size);
		return new SettingsStep("set", change, null, _ => context.Reply(BotReply.MpChangedMatchSettings,
			new
			{
				teamType = room.Settings.MatchSettings.TeamType.ToString(),
				winCondition = room.Settings.MatchSettings.WinCondition.ToString(),
				size = size?.ToString() ?? "none"
			}, ct));
	}

	private static bool TryParseSetArguments(IReadOnlyList<string> args, out int teamValue,
		out GameWinCondition? winCondition, out int? size)
	{
		winCondition = null;
		size = null;
		teamValue = 0;
		if (args.Count < 1 || !int.TryParse(args[0], out teamValue) || teamValue is < 0 or > 3) return false;

		return TryParseWinCondition(args, out winCondition) && TryParseSize(args, out size);
	}

	private static bool TryParseWinCondition(IReadOnlyList<string> args, out GameWinCondition? winCondition)
	{
		winCondition = null;
		if (args.Count < 2) return true;
		if (!int.TryParse(args[1], out var winValue) || winValue is < 0 or > 3) return false;

		winCondition = (GameWinCondition)winValue;
		return true;
	}

	private static bool TryParseSize(IReadOnlyList<string> args, out int? size)
	{
		size = null;
		if (args.Count < 3) return true;
		if (!int.TryParse(args[2], out var parsedSize) || parsedSize is < RoomRules.MinPlayers or > RoomRules.MaxPlayers) return false;

		size = parsedSize;
		return true;
	}

	private async Task<SettingsStep?> PrepareMapAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count < 1 || !int.TryParse(args[0], out var beatmapId))
		{
			await context.Reply(BotReply.MpMapUsage, ct);
			return null;
		}

		GameMode? mode = null;
		if (args.Count > 1)
		{
			if (!int.TryParse(args[1], out var modeValue) || modeValue is < 0 or > 3)
			{
				await context.Reply(BotReply.MpMapUsage, ct);
				return null;
			}

			mode = (GameMode)modeValue;
		}

		var beatmap = await beatmaps.GetAsync(beatmapId, ct);
		if (beatmap is null)
		{
			await context.Reply(BotReply.MpNoBeatmapWithId, new { beatmap = beatmapId }, ct);
			return null;
		}

		return new SettingsStep("map",
			new RoomSettingsChange(Beatmap: beatmap.Reference, Mode: ModeFor(beatmap.Metadata.Mode, mode)), null,
			_ => context.Reply(BotReply.MpChangedBeatmap,
				new
				{
					artist = beatmap.Beatmapset.Metadata.Artist,
					title = beatmap.Beatmapset.Metadata.Title,
					version = beatmap.Metadata.VersionName
				}, ct));
	}

	private static GameMode ModeFor(GameMode beatmapMode, GameMode? requested)
	{
		return beatmapMode == GameMode.Standard ? requested ?? beatmapMode : beatmapMode;
	}

	private static async Task<SettingsStep?> PrepareModsAsync(CommandContext context, Room room,
		IReadOnlyList<string> args, CancellationToken ct)
	{
		if (args.Count < 1)
		{
			await context.Reply(BotReply.MpModsUsage, ct);
			return null;
		}

		var before = room.Settings.MatchSettings.Mods;
		var wasFreemod = room.Settings.MatchSettings.Freemods;

		var mods = GameMods.NoMod;
		var freemod = false;
		foreach (var token in args)
		{
			if (token.Equals("None", StringComparison.OrdinalIgnoreCase))
				continue;

			if (token.Equals("Freemod", StringComparison.OrdinalIgnoreCase))
			{
				freemod = true;
				continue;
			}

			if (!ModsExtensions.TryParseStrict(token, out var named, out var unknown))
			{
				await context.Reply(BotReply.MpUnknownMod, new { mod = unknown }, ct);
				return null;
			}

			mods |= named;
		}

		// Combinations the current mode does not allow are dropped (HT with DT keeps HT), not refused.
		mods = mods.RemoveInvalidMods(room.Settings.MatchSettings.Mode);
		return new SettingsStep("mods", new RoomSettingsChange(Mods: mods, Freemods: freemod), null, _ =>
		{
			var after = room.Settings.MatchSettings.Mods;
			var isFreemod = room.Settings.MatchSettings.Freemods;
			return context.Say(DescribeModChange(context.Replies, before, after, wasFreemod, isFreemod), ct);
		});
	}

	private static string DescribeModChange(IReplies<BotReply> replies, GameMods before, GameMods after, bool wasFreemod,
		bool isFreemod)
	{
		var enabled = after & ~before;
		var disabled = before & ~after;
		var parts = new List<string>();

		if (enabled != GameMods.NoMod)
			parts.Add(replies.Text(BotReply.MpEnabledMods, new { mods = enabled.ToString() }));
		if (disabled != GameMods.NoMod)
			parts.Add(replies.Text(BotReply.MpDisabledMods, new { mods = disabled.ToString() }));
		switch (wasFreemod)
		{
			case true when !isFreemod:
				parts.Add(replies.Text(BotReply.MpDisabledFreemod));
				break;
			case false when isFreemod:
				parts.Add(replies.Text(BotReply.MpEnabledFreemod));
				break;
		}

		return parts.Count > 0 ? string.Join(", ", parts) : replies.Text(BotReply.MpNoModChanges);
	}
}

/// <summary>A command that changes the room's settings, read and ready to be applied together with others of its tier.</summary>
/// <param name="Command">The subcommand, for naming it in a refusal.</param>
/// <param name="Change">The settings it asks for.</param>
/// <param name="Locked">Whether it locks or unlocks the room's slots, or <see langword="null"/> when it does neither.</param>
/// <param name="Confirm">Says what the command did once it is applied.</param>
internal sealed record SettingsStep(string Command, RoomSettingsChange Change, bool? Locked,
	Func<CancellationToken, Task> Confirm);
