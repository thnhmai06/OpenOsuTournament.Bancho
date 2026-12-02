using System.Text.Json;
using Basil.Application.Multiplayer.Messages;
using Basil.Application.Multiplayer.Objects;
using Basil.Application.Multiplayer.Registry;
using Basil.Application.Shared.Paging;
using Basil.Domain.Multiplayer.Room;
using Basil.Gateway.Limits;
using Basil.Host.Rest.Http;
using Basil.Host.Rest.Sse;
using Basil.Host.Shared.Views;
using Mediator;
using Room = Basil.Application.Multiplayer.Objects.Rooms.Room;

namespace Basil.Host.Rest.Routes;

internal static class RoomRoutes
{
	public static void MapRooms(this RouteGroupBuilder v1)
	{
		var rooms = v1.MapGroup("/rooms").WithTags("Rooms");

		rooms.MapGet("/", ListAsync).Admitted(WorkClass.Listing).ReturnsList<RoomView>().WithSummary("List rooms.")
			.WithDescription("""
			                 Lists tournament rooms only. `query` uses the room search syntax: free text matches the room's name; `host:`, `creator:` and `player:` take an account name or id; `status:` takes `open`, `locked` or `playing`; `mode:` takes `standard`, `taiko`, `catch` or `mania`; `password:` takes `yes` or `no`. Rooms are ordered by id. Private rooms are listed only for those who may view them. Rooms are identified by the id of their match.
			                 """);
		rooms.MapPost("/", CreateAsync).Takes<CreateRoomRequest>().Returns<CreatedRoomView>(201)
			.Errors((403, "The caller lacks the Player or Tournament privilege.")).WithSummary("Create a room.")
			.WithDescription("""
			                 Opens a tournament room; only a caller with tournament management can. The caller becomes its creator, and its host when their game client is online and in no room. A room without a password is given a random one, which the answer carries with the invite link. While room creation is locked, nobody can create a room.
			                 """);
		rooms.MapGet("/{id:int}", GetAsync).Sse().WithSummary("Stream a room.")
			.WithDescription("""
			                 The response is streamed using Server-Sent Events. The first event is the room record with its slots, referees and bans; after that a bundle arrives every second in which the room changed, carrying the room as it is after each change. The stream ends with a `closed` event when the room closes. The stream carries no gameplay or scores; they are in the match report.

			                 A private room the caller may not view, a room that is closed, a normal room and an unknown id are answered with 404.
			                 """);

		foreach (var command in RoomCommands.All) Command(rooms, command);
	}

	private static void Command(RouteGroupBuilder rooms, RoomCommand command)
	{
		rooms.MapPost("/{id:int}/" + command.Name, async (HttpContext context, int id, ISender sender) =>
		{
			if (await Find(context, sender, id) is not { } room) return Api.NotFound("No such room.");

			if (await sender.Send(new MayCommandRoom(context.Session(), room, command.Roles), context.RequestAborted) is
			    var may and not RoomActionResult.Ok)
				return may.Refusal();

			object? body = null;
			if (command.Body is { } type)
			{
				var (read, refusal) = await context.ReadBodyAsync(type);
				if (refusal is not null) return refusal;

				body = read;
			}

			var result = await command.Run(new RoomCall(sender, context.Session(), room), body,
				context.RequestServices, context.RequestAborted);
			return command.AnswersPassword
				? result.Answer(() => RoomPasswordView.Of(room))
				: result.Answer(() => RoomView.Of(room));
		}).WithSummary(command.Summary).WithDescription(RoomCommands.Describe(command)).WithTags("Rooms")
			.WithMetadata(new ResponseData(command.AnswersPassword ? typeof(RoomPasswordView) : typeof(RoomView), false))
			.WithMetadata(command.Body is { } body ? new RequestBody(body) : new object());
	}

	private static async Task<Room?> Find(HttpContext context, ISender sender, int id)
	{
		return await sender.Send(new FindRoom(context.Session(), id), context.RequestAborted);
	}

	private static async Task<IResult> ListAsync(HttpContext context, ISender sender, string? query, int? offset,
		int? limit)
	{
		var (page, error) = Targets.Paging(offset, limit);
		if (error is not null) return error;

		var found = await sender.Send(
			new ListRooms(context.Session(), RoomQuery.Parse(query ?? string.Empty), page!),
			context.RequestAborted);
		return Api.Paged(new Page<RoomView>([.. found.Items.Select(RoomView.Of)], found.HasNext), page);
	}

	private static async Task<IResult> GetAsync(HttpContext context, ISender sender, int id)
	{
		if (await Find(context, sender, id) is not { } room) return Api.NotFound("No such room.");

		return await context.StreamAsync(KeyOf(id), _ => Task.FromResult<(object, string?)>((RoomView.Of(room), null)));
	}

	internal static string KeyOf(int roomId)
	{
		return $"room:{roomId}";
	}

	private static async Task<IResult> CreateAsync(HttpContext context, ISender sender)
	{
		if (await sender.Send(new MayOpenTournamentRoom(context.Session()), context.RequestAborted) is
		    var may and not LobbyResult.Ok)
			return may.Refusal();

		var (request, refused) = await context.ReadBodyAsync<CreateRoomRequest>();
		if (refused is not null) return refused;

		if (string.IsNullOrWhiteSpace(request!.Name)) return Api.Invalid("name is required.");

		var (room, result) = await sender.Send(new OpenRoom(context.Session(),
				request.Name, request.Password ?? string.Empty, RoomSource.Api,
				request.IsPrivate ?? false),
			context.RequestAborted);
		return result == LobbyResult.Ok ? Api.Created(CreatedRoomView.Of(room!)) : result.Refusal();
	}
}