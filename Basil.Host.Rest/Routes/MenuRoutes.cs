using System.Globalization;
using Basil.Application.Content.Messages;
using Basil.Application.Servers.Messages.Content;
using Basil.Application.Servers.Objects;
using Basil.Application.Shared.Settings;
using Basil.Domain.Content;
using Basil.Gateway.Limits;
using Basil.Application.Sessions.Objects;
using Basil.Host.Rest.Http;
using Basil.Host.Shared.Http;
using Basil.Host.Shared.Views;
using Mediator;

namespace Basil.Host.Rest.Routes;

internal static class MenuRoutes
{
	public static void MapMenu(this RouteGroupBuilder v1)
	{
		var faqs = v1.MapGroup("/faqs").WithTags("Faqs");
		faqs.MapGet("/",
				async (ISender sender, CancellationToken ct) => Api.Ok(await sender.Send(new ListFaqs(), ct)))
			.Admitted(WorkClass.Listing)
			.Returns<IReadOnlyList<string>>()
			.WithSummary("List FAQ entries.")
			.WithDescription("An entry in a folder has the folder in its name, separated by `:`.");
		faqs.MapGet("/{entry}", GetFaqAsync).Returns<FaqView>().Fails(RestErrors.NoSuchFaqEntry)
			.Throws<InvalidFaqNameException>()
			.WithSummary("Get a FAQ entry.")
			.WithDescription("Reads the text of one entry.");
		faqs.MapPut("/{entry}", SaveFaqAsync).Takes<FaqRequest>().Refuses(ServerActionResult.Denied)
			.Fails(RestErrors.TextRequired).Throws<InvalidFaqNameException>()
			.WithSummary("Replace a FAQ entry.")
			.WithDescription("Needs the Moderator or Owner privilege. Creates the entry when no entry has the name.");
		faqs.MapDelete("/{entry}", DeleteFaqAsync)
			.Refuses(ServerActionResult.Denied, ServerActionResult.NotFound).Throws<InvalidFaqNameException>()
			.WithSummary("Delete a FAQ entry.")
			.WithDescription("Needs the Moderator or Owner privilege; a caller without it is refused with 403 whether or not the entry exists.");

		var menu = v1.MapGroup("/menu").WithTags("Menu");
		menu.MapGet("/banners", ListBannersAsync).Admitted(WorkClass.Listing)
			.Returns<IReadOnlyList<BannerView>>()
			.WithSummary("List main-menu banners.")
			.WithDescription("Each banner says whether it is current.");
		menu.MapPost("/banners", AddBannerAsync).Admitted(WorkClass.Upload).DisableAntiforgery()
			.TakesForm(
				new FormField("image", "The picture of the banner: a PNG, JPEG, GIF or WebP.", true, true),
				new FormField("url", "The HTTP or HTTPS address the banner opens.", true),
				new FormField("begins", "An ISO 8601 time; the banner shows from then. Without it the banner has no start."),
				new FormField("expires", "An ISO 8601 time; the banner stops showing then. Without it the banner has no end."))
			.Returns<BannerView>(201).Refuses(ServerActionResult.Denied)
			.Fails(RestErrors.MenuFormRequired, RestErrors.MenuImageTooLarge, RestErrors.ImageFieldMissing,
				RestErrors.UrlInvalid, RestErrors.BannerTimesInvalid)
			.Throws<InvalidFileNameException>().Throws<InvalidAddressException>()
			.Throws<InvalidBannerWindowException>()
			.WithSummary("Create a main-menu banner.")
			.WithDescription("""
			                 Needs the Moderator or Owner privilege. A banner without `begins` and `expires` is always current.

			                 An image over the size limit for menu images (10 MB by default) is refused with 413 when its size is declared, and by closing the connection otherwise; content that is not a PNG, JPEG, GIF or WebP picture closes the connection.
			                 """);
		menu.MapDelete("/banners/{image}", DeleteBannerAsync)
			.Refuses(ServerActionResult.Denied, ServerActionResult.NotFound)
			.WithSummary("Delete a main-menu banner.")
			.WithDescription("Needs the Moderator or Owner privilege. The banner is named by the file name of its `image`.");
		menu.MapGet("/seasonals", async (ISender sender, CancellationToken ct) =>
				Api.Ok((await sender.Send(new ListSeasonals(), ct)).Select(r => Path.GetFileName(r.Value)).ToList()))
			.Admitted(WorkClass.Listing)
			.Returns<IReadOnlyList<string>>()
			.WithSummary("List seasonal backgrounds.")
			.WithDescription("Each item is the file name of a background.");
		menu.MapPost("/seasonals", AddSeasonalAsync).Admitted(WorkClass.Upload).DisableAntiforgery()
			.TakesForm(new FormField("image", "The background: a PNG, JPEG, GIF or WebP.", true, true))
			.Returns<string>(201, "The file name of the new background.").Refuses(ServerActionResult.Denied)
			.Fails(RestErrors.MenuFormRequired, RestErrors.MenuImageTooLarge, RestErrors.ImageFieldMissing)
			.Throws<InvalidFileNameException>()
			.WithSummary("Create a seasonal background.")
			.WithDescription("""
			                 Needs the Moderator or Owner privilege. The answer is the file name of the new background.

			                 An image over the size limit for menu images (10 MB by default) is refused with 413 when its size is declared, and by closing the connection otherwise; content that is not a PNG, JPEG, GIF or WebP picture closes the connection.
			                 """);
		menu.MapDelete("/seasonals/{image}", DeleteSeasonalAsync)
			.Refuses(ServerActionResult.Denied, ServerActionResult.NotFound)
			.WithSummary("Delete a seasonal background.")
			.WithDescription("Needs the Moderator or Owner privilege. The background is named by its file name.");
		menu.MapGet("/icon", async (ISender sender, CancellationToken ct) =>
		{
			var icon = (await sender.Send(new ReadSettings(), ct)).MenuIcon;
			return Api.Ok(new IconView(icon.Image is { } image ? Path.GetFileName(image.Value) : null,
				icon.Url?.AbsoluteUri));
		}).Returns<IconView>().WithSummary("Get the main-menu icon.")
			.WithDescription("`image` and `url` are `null` when the icon has none.");
		menu.MapPut("/icon", SetIconAsync).Admitted(WorkClass.Upload).DisableAntiforgery()
			.TakesForm(
				new FormField("image", "The picture of the icon: a PNG, JPEG, GIF or WebP. Without it the current picture stays.",
					false, true),
				new FormField("url", "The HTTP or HTTPS address the icon opens. Without it the icon has no link."))
			.Refuses(ServerActionResult.Denied)
			.Fails(RestErrors.MenuFormRequired, RestErrors.MenuImageTooLarge, RestErrors.UrlInvalid)
			.Throws<InvalidFileNameException>().Throws<InvalidAddressException>()
			.WithSummary("Replace the main-menu icon.")
			.WithDescription("""
			                 Needs the Moderator or Owner privilege.

			                 An image over the size limit for menu images (10 MB by default) is refused with 413 when its size is declared, and by closing the connection otherwise; content that is not a PNG, JPEG, GIF or WebP picture closes the connection.
			                 """);
		menu.MapDelete("/icon", async (HttpContext context, ISender sender) =>
				(await sender.Send(new ClearMenuIcon(context.Session()), context.RequestAborted)).Answer())
			.Refuses(ServerActionResult.Denied, ServerActionResult.NotFound)
			.WithSummary("Delete the main-menu icon.")
			.WithDescription("Needs the Moderator or Owner privilege; the icon loses its picture and its link. An icon that has neither is answered with 404.");
	}

	/// <param name="entry">The name of the entry; an entry in a folder has the folder in its name, separated by <c>:</c>.</param>
	internal static async Task<IResult> GetFaqAsync(string entry, ISender sender, CancellationToken ct)
	{
		return await sender.Send(new ReadFaq(entry), ct) is { } text
			? Api.Ok(new FaqView(entry, text))
			: Api.Error(RestErrors.NoSuchFaqEntry);
	}

	/// <param name="entry">The name of the entry; an entry in a folder has the folder in its name, separated by <c>:</c>.</param>
	internal static async Task<IResult> SaveFaqAsync(HttpContext context, string entry, ISender sender)
	{
		if (await sender.Send(new MayChangeFaq(context.Session()), context.RequestAborted) is
		    var may and not ServerActionResult.Ok)
			return may.Refusal();

		var (request, refused) = await context.ReadBodyAsync<FaqRequest>();
		if (refused is not null) return refused;

		if (request!.Text is null) return Api.Error(RestErrors.TextRequired);
		return (await sender.Send(new SaveFaq(context.Session(), entry, request.Text), context.RequestAborted))
			.Answer();
	}

	/// <param name="entry">The name of the entry; an entry in a folder has the folder in its name, separated by <c>:</c>.</param>
	internal static async Task<IResult> DeleteFaqAsync(HttpContext context, string entry, ISender sender)
	{
		return (await sender.Send(new DeleteFaq(context.Session(), entry), context.RequestAborted)).Answer();
	}

	internal static async Task<IResult> ListBannersAsync(ISender sender, TimeProvider clock,
		CancellationToken ct)
	{
		var now = clock.GetUtcNow();
		return Api.Ok((await sender.Send(new ListBanners(), ct)).Select(b =>
			BannerView.Of(b, now)).ToList());
	}

	// Judges a menu upload before its body is read: the size it declares, then who asks.
	private static async Task<IResult?> EarlyAsync(HttpContext context, ISender sender, ApiSession session)
	{
		var limit = (await sender.Send(new ReadSettings(), context.RequestAborted)).Uploads.MenuImageMaxSize;
		if (!UploadRequest.Accept(context, limit))
			return Api.Error(RestErrors.MenuImageTooLarge);

		var early = await sender.Send(new MayChangeMenu(session), context.RequestAborted);
		return early == ServerActionResult.Ok ? null : early.Refusal();
	}

	private static async Task<UploadForm> ReadImageAsync(HttpContext context, ISender sender, params string[] fields)
	{
		var limit = (await sender.Send(new ReadSettings(), context.RequestAborted)).Uploads.MenuImageMaxSize;
		return await UploadForm.ReadAsync(context, "image", UploadSignature.Image, limit, fields, false,
			context.RequestAborted);
	}

	internal static async Task<IResult> AddBannerAsync(HttpContext context, ISender sender, TimeProvider clock)
	{
		if (!context.Request.HasFormContentType) return Api.Error(RestErrors.MenuFormRequired);

		var session = context.Session();
		if (await EarlyAsync(context, sender, session) is { } refused) return refused;

		return await UploadRequest.GuardAsync(context, "POST /v1/menu/banners", $"user {session.Record.Id}",
			async () =>
			{
				await using var form = await ReadImageAsync(context, sender, "url", "begins", "expires");
				if (form.File is null) return Api.Error(RestErrors.ImageFieldMissing);
				if (!Uri.TryCreate(form.Field("url"), UriKind.Absolute, out var url))
					return Api.Error(RestErrors.UrlInvalid);
				if (!TryTime(form.Field("begins"), out var begins) || !TryTime(form.Field("expires"), out var expires))
					return Api.Error(RestErrors.BannerTimesInvalid);

				var (result, banner) = await sender.Send(
					new AddMenuBanner(session, form.FileName!, form.File, url, begins, expires),
					context.RequestAborted);
				return result == ServerActionResult.Ok
					? Api.Created(BannerView.Of(banner!, clock.GetUtcNow()))
					: result.Refusal();
			});
	}

	private static bool TryTime(string text, out DateTimeOffset? value)
	{
		value = null;
		if (text.Length == 0) return true;

		var ok = DateTimeOffset.TryParse(text, null, DateTimeStyles.RoundtripKind, out var parsed);
		value = ok ? parsed : null;
		return ok;
	}

	/// <param name="image">The file name of the banner's image.</param>
	internal static async Task<IResult> DeleteBannerAsync(HttpContext context, string image, ISender sender)
	{
		return (await sender.Send(new DeleteMenuBanner(context.Session(), image), context.RequestAborted)).Answer();
	}

	internal static async Task<IResult> AddSeasonalAsync(HttpContext context, ISender sender)
	{
		if (!context.Request.HasFormContentType) return Api.Error(RestErrors.MenuFormRequired);

		var session = context.Session();
		if (await EarlyAsync(context, sender, session) is { } refused) return refused;

		return await UploadRequest.GuardAsync(context, "POST /v1/menu/seasonals", $"user {session.Record.Id}",
			async () =>
			{
				await using var form = await ReadImageAsync(context, sender);
				if (form.File is null) return Api.Error(RestErrors.ImageFieldMissing);

				var (result, image) = await sender.Send(new AddMenuSeasonal(session, form.FileName!, form.File),
					context.RequestAborted);
				return result == ServerActionResult.Ok
					? Api.Created(Path.GetFileName(image!.Value.Value))
					: result.Refusal();
			});
	}

	/// <param name="image">The file name of the background.</param>
	internal static async Task<IResult> DeleteSeasonalAsync(HttpContext context, string image, ISender sender)
	{
		return (await sender.Send(new DeleteMenuSeasonal(context.Session(), image), context.RequestAborted)).Answer();
	}

	internal static async Task<IResult> SetIconAsync(HttpContext context, ISender sender)
	{
		if (!context.Request.HasFormContentType) return Api.Error(RestErrors.MenuFormRequired);

		var session = context.Session();
		if (await EarlyAsync(context, sender, session) is { } refused) return refused;

		return await UploadRequest.GuardAsync(context, "PUT /v1/menu/icon", $"user {session.Record.Id}",
			async () =>
			{
				await using var form = await ReadImageAsync(context, sender, "url");
				Uri? url = null;
				if (form.Field("url") is { Length: > 0 } text && !Uri.TryCreate(text, UriKind.Absolute, out url))
					return Api.Error(RestErrors.UrlInvalid);

				return (await sender.Send(new SetMenuIcon(session, form.FileName, form.File, url),
					context.RequestAborted)).Answer();
			});
	}

	/// <summary>The text of a help entry.</summary>
	/// <param name="Text">The new text of the entry.</param>
	public sealed record FaqRequest(string? Text);
}