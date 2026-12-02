using Basil.Application.Multiplayer.Messages;
using Basil.Domain.Multiplayer.Room;
using Mediator;

namespace Basil.Infrastructure.Multiplayer.Handlers;

internal sealed class SetModsHandler : IRequestHandler<SetMods, RoomActionResult>
{
	public ValueTask<RoomActionResult> Handle(SetMods request, CancellationToken ct)
	{
		var scoped = request.Room.ScopeTo(request.Actor);
		return new ValueTask<RoomActionResult>(scoped.HostControls.MayControl
			? scoped.HostControls.SetModsAsync(request.Mods)
			: scoped.Slots.SetModsAsync(request.Mods));
	}
}