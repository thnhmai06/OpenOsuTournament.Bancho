using Basil.Application.Multiplayer.Messages;
using Basil.Application.Multiplayer.Objects;
using Basil.Application.Sessions.Registry;
using Mediator;

namespace Basil.Infrastructure.Multiplayer.Handlers;

internal sealed class ApplyRoomPeopleHandler(SessionRegistry registry)
	: IRequestHandler<ApplyRoomPeople, (RoomTargetResult Outcome, int Failed)>
{
	public async ValueTask<(RoomTargetResult Outcome, int Failed)> Handle(ApplyRoomPeople request,
		CancellationToken ct)
	{
		return await request.Room.ScopeTo(request.Actor).Members
			.ApplyPeopleAsync(request.Changes, id => registry.Online.FirstOrDefault(pair => pair.Key.Id == id).Value);
	}
}
