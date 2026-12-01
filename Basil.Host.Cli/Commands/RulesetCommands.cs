using Basil.Application.Rulesets.Messages;
using Basil.Host.Shared.Info;
using Mediator;

namespace Basil.Host.Cli.Commands;

public static class RulesetReplies
{
	public const string ReloadStarted = "Reloading beatmaps in the background.";
}

internal static class RulesetCommands
{
	public static IEnumerable<CommandDef> Create()
	{
		yield return new CommandDef
		{
			Pattern = "version", Route = "GET /v1/version", Offline = true, NeedsStorage = false,
			Summary = "Shows the application version and the osu! ruleset version.", Run = VersionAsync
		};
	}

	private static async Task<int> VersionAsync(CommandCall call)
	{
		call.Output.Fields([
			("version", AppVersion.Current),
			("ruleset", await call.Get<ISender>().Send(new GetRulesetVersion(), call.CancellationToken))
		]);
		return ExitCodes.Success;
	}
}