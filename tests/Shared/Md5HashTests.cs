using Basil.Shared.Structures.Cryptography;

namespace Basil.Shared.Tests;

public sealed class Md5HashTests
{
	// RFC 1321, appendix A.5: MD5("") = d41d8cd98f00b204e9800998ecf8427e.
	[Fact]
	public void EmptyInput_HashesToRfc1321Vector()
	{
		new Md5Hash([]).HashValue.Should().Be("d41d8cd98f00b204e9800998ecf8427e");
	}
}
