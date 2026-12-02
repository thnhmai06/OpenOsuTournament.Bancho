using Basil.Protocol.Irc.Models;

namespace Basil.Protocol.Irc.Tests;

public sealed class IrcMessageTests
{
	// RFC 1459, 2.3.1: the trailing parameter after " :" may contain spaces.
	[Fact]
	public void Parse_TrailingParameter_KeepsSpaces()
	{
		var message = IrcMessage.Parse("PRIVMSG #osu :hello there", null);

		message.Command.Should().Be("PRIVMSG");
		message.Parameters.Should().Equal("#osu", "hello there");
	}
}
