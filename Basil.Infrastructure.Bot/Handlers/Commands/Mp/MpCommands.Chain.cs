using Basil.Application.Bot.Commands;
using Basil.Application.Bot.Replies;
using Basil.Application.Multiplayer.Messages;
using Basil.Application.Multiplayer.Objects;
using Basil.Domain.Game;
using Basil.Domain.Multiplayer.Room;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Infrastructure.Bot.Handlers.Commands.Mp;

internal sealed partial class MpCommands
{
	// ── command chains ───────────────────────────────────────────────────────────────────

	/// <summary>Runs the commands of a chain on the room of the channel they were typed in.</summary>
	/// <param name="context">Where the chain was typed.</param>
	/// <param name="root">The chain, already checked to hold only commands that may be chained.</param>
	/// <returns>Whether the chain as a whole succeeded, by the boolean logic of its operators.</returns>
	public async Task<bool> ExecuteChainAsync(CommandContext context, ChainNode root, CancellationToken ct)
	{
		if (RoomOf(context) is not { } room)
		{
			await context.Reply(BotReply.MpNotInRoomChannel, ct);
			return false;
		}

		return await EvaluateAsync(NameRoom(context, room), room, root, new ChainRun(), ct);
	}

	// The commands run so far, for the chat allowance: the message itself already took the first one.
	private sealed class ChainRun
	{
		public int Taken { get; set; }

		public bool Stopped { get; set; }
	}

	private async Task<bool> EvaluateAsync(CommandContext context, Room room, ChainNode node, ChainRun run,
		CancellationToken ct)
	{
		if (node is ChainCommand command) return await RunLeafAsync(context, room, command, run, ct);

		var branch = (ChainBranch)node;
		if (branch.Operator is ChainOperator.And)
			return await EvaluateAsync(context, room, branch.Left, run, ct) &&
			       await EvaluateAsync(context, room, branch.Right, run, ct);

		return await RunSidesAsync(context, room, Sides(branch), run, ct);
	}

	// The sides of a run of ';' written without parentheses, in the order they were written.
	private static List<ChainNode> Sides(ChainBranch branch)
	{
		var sides = new List<ChainNode>();
		ChainNode node = branch;
		var top = true;
		while (node is ChainBranch { Operator: ChainOperator.Semicolon } current && (top || !current.Grouped))
		{
			sides.Insert(0, current.Right);
			node = current.Left;
			top = false;
		}

		sides.Insert(0, node);
		return sides;
	}

	// Every side runs. Clauses go first, in the order written; then the single commands, tier by tier, each tier in
	// the order written. The run succeeds when any side did.
	private async Task<bool> RunSidesAsync(CommandContext context, Room room, List<ChainNode> sides, ChainRun run,
		CancellationToken ct)
	{
		var succeeded = false;
		foreach (var clause in sides.Where(side => side is not ChainCommand))
			succeeded |= await EvaluateAsync(context, room, clause, run, ct);

		var commands = sides.OfType<ChainCommand>().Select(Read).ToList();
		foreach (var tier in commands.Select(read => read.Tier).Distinct().Order())
		{
			var group = commands.Where(read => read.Tier == tier).ToList();
			if (tier <= 4)
			{
				var charged = new List<(string, IReadOnlyList<string>)>();
				foreach (var read in group)
					if (await ChargeAsync(context, read.Text, run, ct))
						charged.Add((read.Subcommand, read.Args));

				if (charged.Count > 0)
					succeeded |= await Guarded(context, ct, () => RunTierAsync(context, room, tier, charged, ct));
				continue;
			}

			foreach (var read in group)
				succeeded |= await RunReadAsync(context, room, read, run, ct);
		}

		return succeeded;
	}

	private async Task<bool> RunLeafAsync(CommandContext context, Room room, ChainCommand command, ChainRun run,
		CancellationToken ct)
	{
		return await RunReadAsync(context, room, Read(command), run, ct);
	}

	private async Task<bool> RunReadAsync(CommandContext context, Room room, ReadCommand read, ChainRun run,
		CancellationToken ct)
	{
		if (!await ChargeAsync(context, read.Text, run, ct)) return false;

		return await Guarded(context, ct, () => Tiers.ContainsKey(read.Subcommand)
			? RunInRoomAsync(context, room, read.Subcommand, read.Args, ct)
			: UnknownSubcommandAsync(context, read.Subcommand, ct));
	}

	// Each command of a chain counts against the chat allowance like a message; the message took the first.
	private async Task<bool> ChargeAsync(CommandContext context, string text, ChainRun run, CancellationToken ct)
	{
		if (run.Stopped) return false;
		if (run.Taken++ == 0 || allowance.TryTake(context.Actor)) return true;

		run.Stopped = true;
		await context.Reply(BotReply.BotChainRateLimited, new { command = text }, ct);
		return false;
	}

	private sealed record ReadCommand(string Text, string Subcommand, IReadOnlyList<string> Args, int Tier);

	private static ReadCommand Read(ChainCommand command)
	{
		var tokens = CommandLine.Tokenize(command.Text.StartsWith(ChatCommands.CommandPrefix, StringComparison.Ordinal)
			? command.Text[ChatCommands.CommandPrefix.Length..]
			: command.Text);
		var subcommand = tokens.Count > 1 ? tokens[1].ToLowerInvariant() : "";
		return new ReadCommand(command.Text, subcommand, [.. tokens.Skip(2)],
			Tiers.GetValueOrDefault(subcommand, 5));
	}

	// ── tiers 1 to 4 ─────────────────────────────────────────────────────────────────────

	/// <summary>Runs the commands of one tier that change the room: the changes of the tier are checked together and applied once, all or nothing.</summary>
	private async Task<bool> RunTierAsync(CommandContext context, Room room, int tier,
		IReadOnlyList<(string Subcommand, IReadOnlyList<string> Args)> commands, CancellationToken ct)
	{
		return tier <= 3
			? await RunSettingsTierAsync(context, room, commands, ct)
			: await RunPeopleTierAsync(context, room, commands, ct);
	}

	private async Task<bool> RunSettingsTierAsync(CommandContext context, Room room,
		IReadOnlyList<(string Subcommand, IReadOnlyList<string> Args)> commands, CancellationToken ct)
	{
		var steps = new List<SettingsStep>();
		var allRead = true;
		foreach (var (subcommand, args) in commands)
		{
			if (await RefusedAsync(context, room, subcommand, ct) ||
			    await PrepareSettingsAsync(context, room, subcommand, args, ct) is not { } step)
			{
				allRead = false;
				continue;
			}

			steps.Add(step);
		}

		if (steps.Count == 0) return false;

		var change = steps.Aggregate(new RoomSettingsChange(), (merged, step) => merged.Merge(step.Change));
		var locked = steps.LastOrDefault(step => step.Locked is not null)?.Locked;
		var outcome = RoomActionResult.Ok;
		try
		{
			if (change != new RoomSettingsChange())
				outcome = await sender.Send(new ConfigureRoom(context.Actor, room, change), ct);
			if (outcome == RoomActionResult.Ok && locked is { } slotsLocked)
				outcome = await sender.Send(new SetRoomLocked(context.Actor, room, slotsLocked), ct);
		}
		catch (InvalidModsException)
		{
			await RefuseAsync(context, steps.Count, Names(steps.Select(step => step.Command)),
				context.Replies.Text(BotReply.MpInvalidMods), ct);
			return false;
		}
		catch (InvalidRoomSettingsException)
		{
			await RefuseAsync(context, steps.Count, Names(steps.Select(step => step.Command)),
				context.Replies.Text(BotReply.MpSettingsInvalid), ct);
			return false;
		}

		if (outcome != RoomActionResult.Ok)
		{
			await RefuseAsync(context, steps.Count, Names(steps.Select(step => step.Command)),
				MpReplies.Describe(context.Replies, outcome), ct);
			return false;
		}

		foreach (var step in steps) await step.Confirm(ct);
		return allRead;
	}

	private async Task<bool> RunPeopleTierAsync(CommandContext context, Room room,
		IReadOnlyList<(string Subcommand, IReadOnlyList<string> Args)> commands, CancellationToken ct)
	{
		var steps = new List<PeopleStep>();
		var allRead = true;
		foreach (var (subcommand, args) in commands)
		{
			if (await RefusedAsync(context, room, subcommand, ct) ||
			    await PreparePeopleAsync(context, room, subcommand, args, ct) is not { } step)
			{
				allRead = false;
				continue;
			}

			steps.Add(step);
		}

		if (steps.Count == 0) return false;

		var (outcome, failed) =
			await sender.Send(new ApplyRoomPeople(context.Actor, room, [.. steps.Select(step => step.Change)]), ct);
		if (outcome != RoomTargetResult.Ok)
		{
			await RefuseAsync(context, steps.Count, steps[Math.Max(failed, 0)].Command,
				MpReplies.Describe(context.Replies, outcome), ct);
			return false;
		}

		foreach (var step in steps) await step.Confirm(ct);
		return allRead;
	}

	private static string Names(IEnumerable<string> commands)
	{
		return string.Join(", ", commands.Distinct());
	}

	// A single command says why it was refused; one of several says that the whole step was left unapplied, and which part.
	private static Task RefuseAsync(CommandContext context, int steps, string part, string reason,
		CancellationToken ct)
	{
		return context.Say(
			steps == 1 ? reason : context.Replies.Text(BotReply.MpChainTierRefused, new { part, reason }), ct);
	}
}
