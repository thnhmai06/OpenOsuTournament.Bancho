using Basil.Protocol.Game.Stable.Wire.Packets;

namespace Basil.Protocol.Game.Stable.Tests;

public sealed class PacketWriterTests
{
	[Fact]
	[Trait("Source", "bancho.py tests/unit/packets_test.py::test_write_pong")]
	public void Pong_WritesHeaderWithEmptyPayload()
	{
		PacketWriter.Build(writer => writer.Pong()).Should().Equal(0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
	}
}
