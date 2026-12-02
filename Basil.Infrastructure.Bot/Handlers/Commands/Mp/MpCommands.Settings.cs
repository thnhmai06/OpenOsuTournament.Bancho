using Basil.Application.Shared.Replies;
using Basil.Application.Bot.Commands;
using Basil.Application.Bot.Replies;
using Basil.Application.Multiplayer.Messages;
using Basil.Domain.Beatmaps;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Room;
using Basil.Domain.Users;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Infrastructure.Bot.Handlers.Commands.Mp;

internal sealed partial class MpCommands
{
	// ── !mp settings ─────────────────────────────────────────────────────────────────────

	private static async Task<bool> SettingsAsync(CommandContext context, Room room,
		CancellationToken ct)
	{
		var replies = context.Replies;
		var lines = new List<string>
		{
			replies.Text(BotReply.MpSettingsRoomName, new { name = room.Settings.Name, room = LabelOf(context, room) }),
			room.Settings.Beatmap is not { } beatmap
				? replies.Text(BotReply.MpSettingsBeatmapNotSelected)
				: replies.Text(BotReply.MpSettingsBeatmap, new { beatmap = beatmap.Id, name = beatmap.FullName }),
			replies.Text(BotReply.MpSettingsTeamMode,
				new
				{
					teamType = room.Settings.MatchSettings.TeamType.ToString(),
					winCondition = room.Settings.MatchSettings.WinCondition.ToString()
				})
		};

		if (ActiveModsLine(replies, room) is { } modsLine) lines.Add(modsLine);

		var creator = room.Creator;
		lines.Add(replies.Text(BotReply.MpSettingsCreator, new { id = creator.Id, name = creator.Value.Name }));

		var none = replies.Text(BotReply.MpNone);
		lines.Add(replies.Text(BotReply.MpSettingsSize, new { size = room.Slots.Count(slot => !slot.Locked) }));
		lines.Add(replies.Text(BotReply.MpSettingsHost,
			new { host = room.State.Members.Host is { } host ? host.Record.Value.Name : none }));
		lines.Add(replies.Text(BotReply.MpSettingsReferees,
			new
			{
				referees = room.Referees.Count == 0
					? none
					: string.Join(", ", room.Referees.Select(referee => referee.Value.Name))
			}));
		lines.Add(replies.Text(BotReply.MpSettingsAccess,
			new
			{
				locked = YesNo(replies, room.Slots.Locked),
				@private = YesNo(replies, room.Settings.IsPrivate),
				password = YesNo(replies, room.Settings.Password.Length > 0)
			}));

		var occupied = room.Slots.Count(slot => slot.Player is not null);
		lines.Add(replies.Text(BotReply.MpSettingsPlayers, new { count = occupied }));

		var showTeam = room.Settings.MatchSettings.TeamType is GameTeamType.TeamVs or GameTeamType.TagTeamVs;
		foreach (var slot in room.Slots)
		{
			if (slot.Player is not { } player) continue;
			lines.Add(SlotLine(replies, room, slot, player, showTeam));
		}

		await context.Say(string.Join('\n', lines), ct);
		return true;
	}

	private static string YesNo(IReplies<BotReply> replies, bool value)
	{
		return replies.Text(value ? BotReply.BotYes : BotReply.BotNo);
	}

	private static string? ActiveModsLine(IReplies<BotReply> replies, Room room)
	{
		var activeMods = new List<string>();
		if (room.Settings.MatchSettings.Mods != GameMods.NoMod)
			activeMods.Add(room.Settings.MatchSettings.Mods.ToString());
		if (room.Settings.MatchSettings.Freemods) activeMods.Add(replies.Text(BotReply.MpFreemod));
		return activeMods.Count > 0
			? replies.Text(BotReply.MpSettingsActiveMods, new { mods = string.Join(", ", activeMods) })
			: null;
	}

	private static string SlotLine(IReplies<BotReply> replies, Room room, RoomSlot slot, UserRecord player,
		bool showTeam)
	{
		var tags = new List<string>();
		if (room.State.Members.Host is not null && player.Equals(room.State.Members.Host.Record))
			tags.Add(replies.Text(BotReply.MpHostTag));
		if (slot.Mods is { } slotMods && slotMods != GameMods.NoMod) tags.Add(slotMods.ToString());
		var tagText = tags.Count > 0
			? replies.Text(BotReply.MpTags, new { tags = string.Join(" / ", tags) })
			: string.Empty;
		var teamText = showTeam && slot.Team is { } team ? $"{team,-5} " : string.Empty;
		return replies.Text(BotReply.MpSettingsSlot, new
		{
			slot = $"{slot.Index,2}",
			status = $"{SlotStatusText(replies, slot.Status),-10}",
			team = teamText,
			id = $"{player.Id,6}",
			name = $"{player.Value.Name,-16}",
			tags = tagText
		});
	}

	private static string SlotStatusText(IReplies<BotReply> replies, RoomSlotStatus? status)
	{
		return status switch
		{
			RoomSlotStatus.NotReady => replies.Text(BotReply.MpSlotStatusNotReady),
			RoomSlotStatus.NoMap => replies.Text(BotReply.MpSlotStatusNoMap),
			_ => status?.ToString() ?? string.Empty
		};
	}
}