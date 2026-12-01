using Basil.Application.Beatmaps.Messages;
using Basil.Application.Beatmaps.Objects;
using Basil.Application.Rulesets.Messages;
using Basil.Host.Rest.Http;
using Mediator;

namespace Basil.Host.Rest.Routes;

internal static class RulesetRoutes
{
	public static void MapRulesets(this RouteGroupBuilder v1)
	{
		v1.MapGet("/version", VersionAsync).WithTags("Version")
			.Returns<VersionBody>().WithSummary("Get the application and ruleset versions.")
			.WithDescription("Names the version of the server and the version of the osu! rulesets it uses.");

		v1.MapPost("/beatmapsets/reload", ReloadAsync).RequireToken().WithTags("Beatmapsets")
			.Returns<object>(202).WithSummary("Update the stored beatmaps.")
			.WithDescription("""
			                 Recomputes every stored beatmap, star rating included, with the rulesets in use. The call answers 202 at once and the work goes on; only one reload runs at a time, and a second request is refused with 409.
			                 """);
	}

	private static async Task<IResult> VersionAsync(ISender sender, CancellationToken ct)
	{
		return Api.Ok(new VersionBody(AppVersion.Current, await sender.Send(new GetRulesetVersion(), ct)));
	}

	private static async Task<IResult> ReloadAsync(HttpContext context, ISender sender)
	{
		var result = await sender.Send(new ReloadBeatmaps(context.Session()), context.RequestAborted);
		return result == BeatmapReloadResult.Ok ? Api.Accepted("Reload started") : result.Refusal();
	}

	internal sealed record VersionBody(string App, string Ruleset);
}