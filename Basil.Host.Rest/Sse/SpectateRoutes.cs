using Basil.Application.Sessions.Messages;
using Basil.Application.Sessions.Objects.Events;
using Basil.Application.Users;
using Basil.Application.Users.Messages;
using Basil.Application.Sessions.Objects;
using Basil.Domain.Sessions;
using Basil.Domain.Game;
using Basil.Domain.Spectating;
using Basil.Domain.Users;
using Basil.Host.Rest.Http;
using Mediator;

namespace Basil.Host.Rest.Sse;

internal static class SpectateRoutes
{
	public static string KeyOf(int userId)
	{
		return "spectate:" + userId;
	}

	public static void MapSpectate(this RouteGroupBuilder users)
	{
		users.MapGet("/{id:int}/spectate", SpectateAsync).RequireToken().Sse()
			.WithSummary("Stream a player.")
			.WithDescription("""
			                 The response is streamed using Server-Sent Events. Opening it spectates the player as an osu! client would: the player sees a spectator, except when they watch themselves, and the spectating privilege applies. A player's block does not prevent it. The stream only watches; it joins no chat channel.

			                 The first event is the snapshot with the player's profile and in-game status. After that, up to once a second, a `replay` event carries the frames and score updates since the previous one and an `activity` event carries the changes of the player's in-game status. The stream stays on the player it was opened on, whatever the viewer's game client does, and ends when the player goes offline.

			                 A player who is not in game is answered with 409.
			                 """);
	}

	private static async Task<IResult> SpectateAsync(HttpContext context, int id, ISender sender)
	{
		if (await sender.Send(new GetUser(id), context.RequestAborted) is not { } record)
			return Api.NotFound("No such user.");

		var connection = context.Session();
		var (spectated, status) = await sender.Send(new SpectateUser(connection, id), context.RequestAborted);
		if (spectated != SessionAuthResult.Ok) return spectated.Refusal();

		var result = await context.StreamAsync(KeyOf(id), _ => Task.FromResult<(object, string?)>((new
		{
			user = new
			{
				id = record.Id, name = record.Value.Name, country = record.Value.Country.ToAcronym().ToLowerInvariant()
			},
			status = StatusOf(status!)
		}, null)), () => _ = StopAsync(sender, connection, id,
			context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(SpectateRoutes))));
		if (result is not SseResult) await sender.Send(new StopSpectating(connection, id));
		return result;
	}

	private static async Task StopAsync(ISender sender, ApiSession connection, int id, ILogger logger)
	{
		try
		{
			await sender.Send(new StopSpectating(connection, id));
		}
		catch (Exception exception)
		{
			logger.LogWarning(exception, "! error spectate stop");
		}
	}

	internal static object StatusOf(UserStatus status)
	{
		return new
		{
			activity = status.Activity, text = status.Detail?.BeatmapReference.FullName ?? string.Empty,
			beatmapId = status.Detail?.BeatmapReference.Id,
			mods = status.Detail?.Mods ?? GameMods.NoMod,
			mode = status.Detail?.Mode ?? GameMode.Standard
		};
	}

	internal static object BundleOf(SpectatorBundle bundle)
	{
		// Compact on purpose: one array per frame instead of an object per frame.
		return new
		{
			action = bundle.Action, sequence = bundle.Sequence,
			frames = bundle.ReplayFrames.Select(f => new object[]
				{ (byte)f.Keys, (byte)f.Drum, f.Position.X, f.Position.Y, (int)f.Time.TotalMilliseconds }),
			score = new
			{
				time = (int)bundle.ScoreFrame.Time.TotalMilliseconds, total = bundle.ScoreFrame.State.TotalScore,
				combo = bundle.ScoreFrame.State.CurrentCombo,
				maxCombo = bundle.ScoreFrame.State.MaxCombo, n300 = bundle.ScoreFrame.State.HitCounts.Num300,
				n100 = bundle.ScoreFrame.State.HitCounts.Num100,
				n50 = bundle.ScoreFrame.State.HitCounts.Num50, geki = bundle.ScoreFrame.State.HitCounts.NumGeki,
				katu = bundle.ScoreFrame.State.HitCounts.NumKatu,
				miss = bundle.ScoreFrame.State.HitCounts.NumMiss, hp = bundle.ScoreFrame.Health
			}
		};
	}
}

internal sealed class SpectateFramesFeed(SseHub hub) : INotificationHandler<SpectatorFramesReceived>
{
	public ValueTask Handle(SpectatorFramesReceived notification, CancellationToken ct)
	{
		hub.Publish(SpectateRoutes.KeyOf(notification.Host.Record.Id), SpectateRoutes.BundleOf(notification.Bundle),
			eventName: "replay");
		return ValueTask.CompletedTask;
	}
}

internal sealed class SpectateStatusFeed(SseHub hub) : INotificationHandler<SessionStatusChanged>
{
	public ValueTask Handle(SessionStatusChanged notification, CancellationToken ct)
	{
		hub.Publish(SpectateRoutes.KeyOf(notification.Session.Record.Id),
			SpectateRoutes.StatusOf(notification.Status), eventName: "activity");
		return ValueTask.CompletedTask;
	}
}

internal sealed class SpectateEnd(SseHub hub) : INotificationHandler<SpectatorLeft>
{
	public ValueTask Handle(SpectatorLeft notification, CancellationToken ct)
	{
		if (notification.Spectator is ApiSession)
			hub.Close(SpectateRoutes.KeyOf(notification.Host.Record.Id), notification.Spectator);
		return ValueTask.CompletedTask;
	}
}