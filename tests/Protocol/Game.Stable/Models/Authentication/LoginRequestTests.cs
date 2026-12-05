using Basil.Domain.Client;
using Basil.Protocol.Game.Stable.Models.Authentication;

namespace Basil.Protocol.Game.Stable.Tests.Models.Authentication;

public sealed class LoginRequestTests
{
	// bancho.py's case with its hash fields replaced by 32-digit hex values, because Basil keeps them as MD5 hashes:
	// path hash a…, adapters hash b…, uninstall hash c…, disk signature hash d….
	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Source",
		"bancho.py tests/unit/api/domains/cho_test.py::test_parse_login_data_handles_protocol_trailing_newline")]
	public void BP_57_Parse_ReadsEveryFieldOfBodyEndingWithNewline()
	{
		var request = LoginRequest.Parse(
			"cmyui\n"u8 +
			"password-md5\n"u8 +
			"b20230814.2cuttingedge|-5|1|"u8 +
			"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa:1.2.3.:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb:"u8 +
			"cccccccccccccccccccccccccccccccc:dddddddddddddddddddddddddddddddd:|1\n"u8);

		request.Username.Should().Be("cmyui");
		request.PasswordMd5.Should().Be("password-md5");
		request.OsuVersion.Should().Be(new OsuVersion(new DateOnly(2023, 8, 14), 2, OsuVersionStream.CuttingEdge));
		request.UtcOffset.Should().Be(-5);
		request.DisplayCity.Should().BeTrue();
		request.BlockNonFriendDms.Should().BeTrue();
		request.Fingerprint.PathHash.HashValue.Should().Be("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
		request.Fingerprint.NetworkAdapters.Adapters.Should().Be("1.2.3.");
		request.Fingerprint.NetworkAdapters.Hash.HashValue.Should().Be("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
		request.Fingerprint.UninstallHash.HashValue.Should().Be("cccccccccccccccccccccccccccccccc");
		request.Fingerprint.DiskSignatureHash.HashValue.Should().Be("dddddddddddddddddddddddddddddddd");
	}
}
