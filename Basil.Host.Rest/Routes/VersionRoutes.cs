using Basil.Application.Rulesets.Messages;
using Basil.Host.Rest.Http;
using Basil.Host.Shared.Info;
using Mediator;

namespace Basil.Host.Rest.Routes;

internal static class VersionRoutes
{
	public static void MapVersion(this RouteGroupBuilder v1)
	{
		v1.MapGet("/version", VersionAsync).WithTags("Version")
			.Returns<VersionBody>().WithSummary("Get the application and ruleset versions.")
			.WithDescription("Names the version of the server and the version of the osu! rulesets it uses.");
	}

	private static async Task<IResult> VersionAsync(ISender sender, CancellationToken ct)
	{
		return Api.Ok(new VersionBody(AppVersion.Current, await sender.Send(new GetRulesetVersion(), ct)));
	}

	internal sealed record VersionBody(string App, string Ruleset);
}