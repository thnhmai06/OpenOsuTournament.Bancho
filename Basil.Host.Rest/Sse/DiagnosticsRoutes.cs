using System.ComponentModel;
using Basil.Application.Diagnostics.Messages;
using Basil.Application.Diagnostics.Objects;
using Basil.Application.Diagnostics.Services;
using Basil.Gateway.Admission;
using Basil.Gateway.RateLimiting;
using Basil.Host.Rest.Http;
using Mediator;

namespace Basil.Host.Rest.Sse;

internal static class DiagnosticsRoutes
{
	private static readonly string[] Categories = [.. DiagnosticsSample.Categories];

	private static readonly string[] Actions = ["gc/collect", "caches/clear", "exceptions/reset"];

	public static void MapDiagnostics(this RouteGroupBuilder v1)
	{
		var diagnostics = v1.MapGroup("/diagnostics").WithTags("Diagnostics");
		diagnostics.MapGet("/",
				(HttpContext c, ISender sender, IDiagnosticsIntake intake) => StreamAsync(c, sender, intake, null))
			.Sse().Refuses(DiagnosticsCommandResult.Denied).Fails(RestErrors.TooManyStreams)
			.Emits(Sample("The sample of every category; sent once, when the stream opens."), Bundle("each of every category"))
			.WithSummary("Stream the diagnostics.")
			.WithDescription("""
			                 The response is streamed using Server-Sent Events. Each sample maps a category name to what the server measured for it.
			                 """);
		diagnostics.MapGet("/{category}",
				(HttpContext c, [Description(CategoryText)] string category, ISender sender, IDiagnosticsIntake intake) =>
					StreamAsync(c, sender, intake, category)).Sse()
			.Refuses(DiagnosticsCommandResult.Denied).Fails(RestErrors.NoSuchDiagnosticsCategory, RestErrors.TooManyStreams)
			.Emits(Sample("The sample of the category; sent once, when the stream opens."), Bundle("of the category"))
			.WithSummary("Stream a diagnostics category.")
			.WithDescription("""
			                 The response is streamed using Server-Sent Events, like the full diagnostics, but each sample is only what the server measured for the category.
			                 """);
		diagnostics.MapPost("/{category}/{**action}", ActionAsync)
			.Refuses(DiagnosticsCommandResult.Denied).Fails(RestErrors.NoSuchDiagnosticsAction, RestErrors.GcRateLimited)
			.WithSummary("Create a maintenance run.")
			.WithDescription("""
			                 The runs are `gc/collect`, which collects garbage and can run once every 30 seconds; `caches/clear`, which answers with the number of files deleted in `data.deleted`; and `exceptions/reset`, which clears the exception tally. Write the run as the `category` and `action` parts of the path, such as `/v1/diagnostics/gc/collect`.
			                 """);
	}

	private const string CategoryText =
		"The category: process, gc, threadpool, runtime, exceptions, http, application, database, stable, irc, events, sessions or connections.";

	private static StreamEvent Sample(string description)
	{
		return new StreamEvent("snapshot", typeof(Dictionary<string, object>), description);
	}

	private static StreamEvent Bundle(string scope)
	{
		return new StreamEvent("bundle", typeof(Dictionary<string, object>),
			$"The newest sample {scope}, sent each second; the data is a list with one sample.", true);
	}

	private static async Task<object> SampleAsync(IDiagnosticsIntake intake, string? category,
		CancellationToken ct)
	{
		var sample = await intake.TakeSampleAsync(ct);
		return category is null ? sample.All : sample[category];
	}

	private static async Task<IResult> StreamAsync(HttpContext context, ISender sender, IDiagnosticsIntake intake,
		string? category)
	{
		var access = await sender.Send(new CheckDiagnosticsAccess(context.Session()), context.RequestAborted);
		if (access != DiagnosticsCommandResult.Ok) return access.Refusal();
		if (category is not null && !Categories.Contains(category, StringComparer.OrdinalIgnoreCase))
			return Api.Error(RestErrors.NoSuchDiagnosticsCategory);

		category = category?.ToLowerInvariant();
		return await context.StreamAsync($"diagnostics:{category ?? "all"}",
			async ct => (await SampleAsync(intake, category, ct), null), null,
			async ct => new SsePoll([new SseEvent(await SampleAsync(intake, category, ct))]));
	}

	/// <param name="category">The first part of the run: <c>gc</c>, <c>caches</c> or <c>exceptions</c>.</param>
	/// <param name="action">The rest of the run: <c>collect</c>, <c>clear</c> or <c>reset</c>.</param>
	internal static async Task<IResult> ActionAsync(HttpContext context, string category, string action, ISender sender,
		Admission admission)
	{
		var access = await sender.Send(new CheckDiagnosticsAccess(context.Session()), context.RequestAborted);
		if (access != DiagnosticsCommandResult.Ok) return access.Refusal();

		var actor = context.Session();
		switch ($"{category}/{action}".ToLowerInvariant())
		{
			case "gc/collect":
				if (admission.Admit(RateRule.GcCollect) is { Allowed: false } refused)
				{
					context.Response.Headers.RetryAfter = AdmissionRefusals.RetryAfterOf(refused);
					return Api.Error(RestErrors.GcRateLimited);
				}

				var collected = await sender.Send(new CollectGarbage(actor), context.RequestAborted);
				return collected == DiagnosticsCommandResult.Ok ? Api.Done("Garbage collected") : collected.Refusal();
			case "caches/clear":
				var (cleared, deleted) = await sender.Send(new ClearCaches(actor), context.RequestAborted);
				return cleared == DiagnosticsCommandResult.Ok ? Api.Ok(new { deleted }, "Cache cleared") : cleared.Refusal();
			case "exceptions/reset":
				var reset = await sender.Send(new ResetExceptions(actor), context.RequestAborted);
				return reset == DiagnosticsCommandResult.Ok ? Api.Done("Exceptions reset") : reset.Refusal();
			default:
				return Api.Error(RestErrors.NoSuchDiagnosticsAction);
		}
	}
}