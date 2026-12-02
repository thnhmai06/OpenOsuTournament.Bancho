using Basil.Application.Bot.Commands;
using Basil.Application.Bot.Replies;
using Basil.Application.Multiplayer.Objects;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Room;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Infrastructure.Bot.Handlers.Commands.Mp;

internal sealed partial class MpCommands
{
	// ── tier 4: what changes the people of the room ──────────────────────────────────────

	/// <summary>Reads a command of the people tier into the change it asks for, saying why when it is malformed or names nobody.</summary>
	private async Task<PeopleStep?> PreparePeopleAsync(CommandContext context, Room room, string subcommand,
		IReadOnlyList<string> args, CancellationToken ct)
	{
		if (subcommand == "clearhost")
			return new PeopleStep(subcommand, new RoomPeopleChange(RoomPeopleAction.ClearHost),
				_ => context.Reply(BotReply.MpClearedMatchHost, ct));

		GameTeam? team = null;
		var slot = 0;
		var nameArguments = args;
		switch (subcommand)
		{
			case "move":
				if (args.Count < 2 || !int.TryParse(args[^1], out slot) || slot is < 1 or > RoomRules.MaxPlayers)
				{
					await context.Reply(BotReply.MpMoveUsage, ct);
					return null;
				}

				nameArguments = [.. args.Take(args.Count - 1)];
				break;
			case "team":
				if (args.Count < 2 || args[^1].ToLowerInvariant() is not ("red" or "blue"))
				{
					await context.Reply(BotReply.MpTeamUsage, ct);
					return null;
				}

				team = args[^1].Equals("red", StringComparison.OrdinalIgnoreCase) ? GameTeam.Red : GameTeam.Blue;
				nameArguments = [.. args.Take(args.Count - 1)];
				break;
			default:
				if (args.Count < 1)
				{
					await context.Reply(UsageOf(subcommand), ct);
					return null;
				}

				break;
		}

		// The command was authorized before this, so looking the name up tells the typist nothing they may not know.
		var target = await ResolveUserAsync(string.Join(' ', nameArguments), ct);
		if (target is null)
		{
			await context.Reply(BotReply.MpUserNotFound, ct);
			return null;
		}

		var player = target.Value.Name;
		var change = new RoomPeopleChange(ActionOf(subcommand), target.Id, slot, team);
		return new PeopleStep(subcommand, change, _ => subcommand switch
		{
			"move" => context.Reply(BotReply.MpMovedToSlot, new { player, slot }, ct),
			"team" => context.Reply(BotReply.MpMovedToTeam,
				new { player, team = team == GameTeam.Red ? "Red" : "Blue" }, ct),
			"host" => context.Reply(BotReply.MpChangedMatchHost, new { player }, ct),
			"invite" => context.Reply(BotReply.MpInvitedToRoom, new { player }, ct),
			"kick" => context.Reply(BotReply.MpKickedFromMatch, new { player }, ct),
			"ban" => context.Reply(BotReply.MpBannedPlayerFromMatch, new { player }, ct),
			"unban" => context.Reply(BotReply.MpUnbannedFromMatch, new { player }, ct),
			"addref" => context.Reply(BotReply.MpAddedReferee, new { player }, ct),
			_ => context.Reply(BotReply.MpRemovedReferee, new { player }, ct)
		});
	}

	private static RoomPeopleAction ActionOf(string subcommand)
	{
		return subcommand switch
		{
			"invite" => RoomPeopleAction.Invite,
			"host" => RoomPeopleAction.SetHost,
			"move" => RoomPeopleAction.Move,
			"team" => RoomPeopleAction.SetTeam,
			"kick" => RoomPeopleAction.Kick,
			"ban" => RoomPeopleAction.Ban,
			"unban" => RoomPeopleAction.Unban,
			"addref" => RoomPeopleAction.AddReferee,
			_ => RoomPeopleAction.RemoveReferee
		};
	}

	private static BotReply UsageOf(string subcommand)
	{
		return subcommand switch
		{
			"invite" => BotReply.MpInviteUsage,
			"host" => BotReply.MpHostUsage,
			"kick" => BotReply.MpKickUsage,
			"ban" => BotReply.MpBanUsage,
			"unban" => BotReply.MpUnbanUsage,
			"addref" => BotReply.MpAddRefUsage,
			_ => BotReply.MpRemoveRefUsage
		};
	}
}

/// <summary>A command that changes the people of the room, read and ready to be applied together with others of its tier.</summary>
/// <param name="Command">The subcommand, for naming it in a refusal.</param>
/// <param name="Change">What it asks for.</param>
/// <param name="Confirm">Says what the command did once it is applied.</param>
internal sealed record PeopleStep(string Command, RoomPeopleChange Change, Func<CancellationToken, Task> Confirm);