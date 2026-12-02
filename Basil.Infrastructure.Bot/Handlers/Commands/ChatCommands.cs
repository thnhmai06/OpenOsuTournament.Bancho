using Basil.Application.Bot.Replies;
using Basil.Application.Bot.Commands;
using Basil.Application.Chat.Objects;
using Basil.Application.Content.Storage;
using Basil.Application.Users.Persistence;
using Basil.Domain.Content;
using Basil.Domain.Users;
using Basil.Infrastructure.Bot.Handlers.Commands.Mp;

namespace Basil.Infrastructure.Bot.Handlers.Commands;

internal sealed class ChatCommands(
	IUserRepository users,
	IFaqStorage faqs,
	MpCommands mpCommands,
	ChannelCommands channelCommands,
	SilenceCommands silenceCommands,
	Random random)
{
	public const string CommandPrefix = "!";

	public async Task<bool> ExecuteAsync(CommandContext context, string text, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(text))
			return false;

		var isPrivate = context.Channel is null;
		var hasPrefix = text.StartsWith(CommandPrefix, StringComparison.Ordinal);

		if (!hasPrefix && !isPrivate)
			return false;

		var parse = CommandLine.Parse(text);
		if (parse.Error is not ChainError.None)
		{
			await ReplyToChainErrorAsync(context, parse.Error, ct);
			return false;
		}

		if (parse.Root is ChainCommand single)
			return await ExecuteSingleAsync(context, single.Text, ct);

		foreach (var command in parse.Commands)
		{
			var tokens = CommandLine.Tokenize(StripPrefix(command.Text));
			if (tokens.Count >= 2 && string.Equals(tokens[0], "mp", StringComparison.OrdinalIgnoreCase)
			    && MpCommands.IsChainable(tokens[1])) continue;

			var name = tokens.Count >= 2 && string.Equals(tokens[0], "mp", StringComparison.OrdinalIgnoreCase)
				? "!mp " + tokens[1]
				: "!" + (tokens.Count > 0 ? tokens[0] : string.Empty);
			await context.Reply(BotReply.BotChainRefusedCommand, new { command = name }, ct);
			return false;
		}

		return await mpCommands.ExecuteChainAsync(context, parse.Root!, ct);
	}

	private static Task ReplyToChainErrorAsync(CommandContext context, ChainError error, CancellationToken ct)
	{
		return error switch
		{
			ChainError.TooLong => context.Reply(BotReply.BotChainTooLong, new { max = CommandLine.MaxCommands }, ct),
			ChainError.TooDeep => context.Reply(BotReply.BotChainTooDeep, new { max = CommandLine.MaxDepth }, ct),
			_ => context.Reply(BotReply.BotChainSyntax, ct)
		};
	}

	private static string StripPrefix(string segmentText)
	{
		return segmentText.StartsWith(CommandPrefix, StringComparison.Ordinal)
			? segmentText[CommandPrefix.Length..]
			: segmentText;
	}

	private async Task<bool> ExecuteSingleAsync(CommandContext context, string segmentText,
		CancellationToken ct)
	{
		var stripped = StripPrefix(segmentText);
		var tokens = CommandLine.Tokenize(stripped);
		if (tokens.Count == 0)
			return false;

		var trigger = tokens[0].ToLowerInvariant();
		var args = tokens.Skip(1).ToArray();

		return trigger switch
		{
			"help" => await HandleHelpAsync(context, args, ct),
			"roll" => await HandleRollAsync(context, args, ct),
			"where" => await HandleWhereAsync(context, args, ct),
			"faq" => await HandleFaqAsync(context, args, ct),
			"mp" => await mpCommands.ExecuteAsync(context, args, ct),
			"channel" => await channelCommands.ExecuteAsync(context, args, ct),
			"silence" => await silenceCommands.SilenceAsync(context, args, ct),
			"unsilence" => await silenceCommands.UnsilenceAsync(context, args, ct),
			_ => await UnknownAsync(context, tokens[0], ct)
		};
	}

	private static async Task<bool> UnknownAsync(CommandContext context, string command, CancellationToken ct)
	{
		await context.ReplyToUnknownCommand(BotReply.BotUnknownCommand, new { command }, ct);
		return false;
	}

	private static async Task<bool> HandleHelpAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count == 0)
		{
			await context.ReplyPrivately(BotReply.BotHelpList,
				new
				{
					commands = string.Join(", ",
						CommandCatalog.All.Where(command => !command.Path.Contains(' ')).Select(command => command.Path))
				}, ct);
			return true;
		}

		var topic = args[0].TrimStart('!').ToLowerInvariant();
		if (topic == "mp")
		{
			await context.SayPrivately(MpCommands.HelpList(context.Replies), ct);
			return true;
		}

		if (CommandCatalog.Line(context.Replies, topic) is not { } line)
		{
			await context.ReplyPrivately(BotReply.BotUnknownCommand, new { command = args[0].TrimStart('!') }, ct);
			return false;
		}

		await context.SayPrivately(line, ct);
		return true;
	}

	private async Task<bool> HandleRollAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		var max = 100;
		if (args.Count > 0)
		{
			if (!int.TryParse(args[0], out max) || max <= 0)
			{
				await context.Reply(BotReply.BotRollUsage, ct);
				return false;
			}
		}

		var roll = random.NextInt64(0, (long)max + 1);
		await context.Reply(BotReply.BotRollResult, new { user = context.Sender.Value.Name, points = roll },
			ct);
		return true;
	}

	private async Task<bool> HandleWhereAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count == 0)
		{
			await context.Reply(BotReply.BotWhereUsage, ct);
			return false;
		}

		var name = string.Join(" ", args);
		var user = await users.GetByNameAsync(name, ct);

		if (user is null)
		{
			await context.Reply(BotReply.MpUserNotFound, ct);
			return true;
		}

		if (user.Value.Country == Country.Xx)
		{
			await context.Reply(BotReply.BotWhereUnknownCountry, new { name = user.Value.Name }, ct);
			return true;
		}

		await context.Reply(BotReply.BotWhereIsIn,
			new { name = user.Value.Name, country = user.Value.Country.Describe() }, ct);
		return true;
	}

	private async Task<bool> HandleFaqAsync(CommandContext context, IReadOnlyList<string> args,
		CancellationToken ct)
	{
		if (args.Count == 0)
		{
			await context.Reply(BotReply.BotFaqUsage, ct);
			return false;
		}

		var query = string.Join(" ", args);

		if (string.Equals(query, "list", StringComparison.OrdinalIgnoreCase))
		{
			var entries = (await faqs.ListAsync(ct)).ToArray();
			if (entries.Length == 0)
			{
				await context.Reply(BotReply.BotNoFaqEntriesAvailable, ct);
				return true;
			}

			await context.Reply(BotReply.BotAvailableFaqEntries, new { entries = string.Join(", ", entries) },
				ct);
			return true;
		}

		var reader = FaqRules.IsValidName(query) ? await faqs.ReadAsync(query, ct) : null;
		if (reader is null)
		{
			await context.Reply(BotReply.BotNoFaqEntryFound, new { entry = query }, ct);
			return true;
		}

		string text;
		using (reader)
		{
			text = await reader.ReadToEndAsync(ct);
		}

		await context.Say(text, ct);
		return true;
	}
}