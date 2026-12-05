using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Basil.Domain.Users;
using Basil.Infrastructure.Shared.Storage;
using FluentAssertions.Execution;
using Microsoft.Extensions.DependencyInjection;

namespace Basil.Host.Rest.Tests;

[Collection(PostgresCollection.Name)]
public sealed class RestEnvelopeTests(PostgresServer server)
{
	private static readonly string[] EnvelopeKeys =
		["success", "code", "message", "data", "meta", "errors", "timestamp"];

	/// <summary>Checks that the host uses I2's temporary storage and restores the process base directory.</summary>
	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "RH-00")]
	[Trait("Source", "write-tests.md")]
	public async Task RH_00_Factory_UsesIsolatedDataDirectory()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		var originalBase = AppContext.BaseDirectory;
		await using var factory = new BasilRestFactory(db);
		using var client = factory.CreateApiClient();
		using var response = await client.GetAsync("/health", ct);
		response.EnsureSuccessStatusCode();
		var paths = factory.Services.GetRequiredService<DataPaths>();
		paths.Root.Should().Be(Path.Combine(db.DataDirectory, "Data"));
		paths.Cache.Path.Should().Be(Path.Combine(db.DataDirectory, "Cache"));
		paths.Temp.Should().Be(Path.Combine(db.DataDirectory, "Temp"));
		AppContext.BaseDirectory.Should().Be(originalBase);
	}

	/// <summary>Pairs privilege refusals with callers authorized to perform the same actions.</summary>
	[Theory]
	[InlineData("/v1/rooms", UserPrivileges.Tournament)]
	[InlineData("/v1/users", UserPrivileges.Moderator)]
	[Trait("Technique", "DT")]
	[Trait("Story", "RH-15")]
	[Trait("Source", "add-an-endpoint.md")]
	public async Task RH_15_AuthorizedCaller_CanCreateResource(string path, UserPrivileges privilege)
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("allowed_caller", "password123", UserPrivileges.Player | privilege, ct);
		var token = await SignInAsync(factory, "allowed_caller", "password123", ct);
		using var client = factory.CreateApiClient(token);
		using var response = await client.PostAsJsonAsync(path,
			new { name = "Authorized room", username = "created_user", password = "password123" }, ct);
		response.StatusCode.Should().Be(HttpStatusCode.Created);
		var json = await ReadJsonAsync(response, ct);
		AssertEnvelopeShape(json, true, 201, factory.Clock.GetUtcNow());
		json.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Object);
		json.GetProperty("meta").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_01_Health_ReturnsSuccessEnvelope()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		using var client = factory.CreateApiClient();

		var response = await client.GetAsync("/health", ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		AssertEnvelopeShape(json, expectedSuccess: true, expectedCode: 200, factory.Clock.GetUtcNow());
		json.GetProperty("data").GetString().Should().Be("healthy");
		json.GetProperty("meta").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "ACC-6")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_02_Login_ReturnsCreatedEnvelopeWithToken()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		var user = await factory.CreateUserAsync("alice_rest", "password123", ct: ct);
		using var client = factory.CreateApiClient();

		var response = await client.PostAsJsonAsync("/v1/auth/login",
			new { username = "alice_rest", password = "password123" }, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.Created);
		AssertEnvelopeShape(json, expectedSuccess: true, expectedCode: 201, factory.Clock.GetUtcNow());
		var data = json.GetProperty("data");
		data.GetProperty("token").GetString().Should().NotBeNullOrWhiteSpace();
		data.GetProperty("userId").GetInt32().Should().Be(user.Id);
		data.GetProperty("sessionId").GetInt64().Should().BeGreaterThan(0);
		data.GetProperty("expiresAt").ValueKind.Should().Be(JsonValueKind.String);
		json.GetProperty("meta").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_03_ListUsers_ReturnsPagedEnvelopeWithMeta()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("paged_user", "password123", ct: ct);
		var token = await SignInAsync(factory, "paged_user", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.GetAsync("/v1/users?offset=0&limit=10", ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		AssertEnvelopeShape(json, expectedSuccess: true, expectedCode: 200, factory.Clock.GetUtcNow());
		json.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Array);
		var meta = json.GetProperty("meta");
		meta.ValueKind.Should().Be(JsonValueKind.Object);
		meta.GetProperty("offset").GetInt32().Should().Be(0);
		meta.GetProperty("limit").GetInt32().Should().Be(10);
		meta.GetProperty("hasNext").GetBoolean().Should().BeFalse();
		json.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_04_Logout_ReturnsDoneEnvelopeWithNullData()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("logout_user", "password123", ct: ct);
		var token = await SignInAsync(factory, "logout_user", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.PostAsync("/v1/auth/logout", content: null, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		AssertEnvelopeShape(json, expectedSuccess: true, expectedCode: 200, factory.Clock.GetUtcNow());
		json.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("meta").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Null);
	}

	[Theory]
	[InlineData("/v1/auth/session", "GET")]
	[InlineData("/v1/users/1", "GET")]
	[InlineData("/v1/rooms", "POST")]
	[Trait("Technique", "EP")]
	[Trait("Story", "API-4")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_05_ProtectedRoute_WithoutToken_Returns401Envelope(string path, string method)
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		using var client = factory.CreateApiClient();

		using var request = new HttpRequestMessage(new HttpMethod(method), path);
		var response = await client.SendAsync(request, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		AssertErrorEnvelope(json, expectedCode: 401, expectedErrorCode: "unauthorized", factory.Clock.GetUtcNow());
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "API-4")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_06_ProtectedRoute_WithInvalidToken_Returns401Envelope()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		using var client = factory.CreateApiClient("not-a-valid-token");

		var response = await client.GetAsync("/v1/auth/session", ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		AssertErrorEnvelope(json, expectedCode: 401, expectedErrorCode: "unauthorized", factory.Clock.GetUtcNow());
	}

	[Fact]
	[Trait("Technique", "DT")]
	[Trait("Story", "TR-3")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_07_CreateRoom_ByPlainPlayer_Returns403PrivilegeDenied()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("plain_player", "password123",
			UserPrivileges.Player | UserPrivileges.Supporter, ct);
		var token = await SignInAsync(factory, "plain_player", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.PostAsJsonAsync("/v1/rooms", new { name = "Match 1" }, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		AssertErrorEnvelope(json, expectedCode: 403, expectedErrorCode: "privilegeDenied", factory.Clock.GetUtcNow());
	}

	[Fact]
	[Trait("Technique", "DT")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_08_CreateUser_ByPlainPlayer_Returns403PrivilegeDenied()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("plain_caller", "password123",
			UserPrivileges.Player | UserPrivileges.Supporter, ct);
		var token = await SignInAsync(factory, "plain_caller", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.PostAsJsonAsync("/v1/users",
			new { username = "new_target", password = "password123" }, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		AssertErrorEnvelope(json, expectedCode: 403, expectedErrorCode: "privilegeDenied", factory.Clock.GetUtcNow());
	}

	[Theory]
	[InlineData("/v1/does-not-exist")]
	[InlineData("/v1/users/999999")]
	[InlineData("/v1/rooms/999999")]
	[Trait("Technique", "EP")]
	[Trait("Story", "API-2")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_09_UnknownRouteOrResource_Returns404Envelope(string path)
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("reader_404", "password123", ct: ct);
		var token = await SignInAsync(factory, "reader_404", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.GetAsync(path, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.NotFound);
		AssertErrorEnvelope(json, expectedCode: 404, expectedErrorCode: "notFound", factory.Clock.GetUtcNow());
	}

	[Theory]
	[InlineData("/v1/users/99999999999999")]
	[InlineData("/v1/users?offset=-1")]
	[Trait("Technique", "BVA")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_10_PathOverflowOrInvalidPaging_Returns422Envelope(string path)
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("reader_422", "password123", ct: ct);
		var token = await SignInAsync(factory, "reader_422", "password123", ct);
		using var client = factory.CreateApiClient(token);

		var response = await client.GetAsync(path, ct);
		var json = await ReadJsonAsync(response, ct);

		using var _ = new AssertionScope();
		response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
		AssertErrorEnvelope(json, expectedCode: 422, expectedErrorCode: "invalid", factory.Clock.GetUtcNow());
	}

	[Fact]
	[Trait("Technique", "BVA")]
	[Trait("Story", "ACC-7")]
	[Trait("Source", "response-envelope.md")]
	public async Task RH_11_MissingLoginFields_AndShortPassword_Return422Envelope()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await using var factory = new BasilRestFactory(db);
		await factory.CreateUserAsync("mod_422", "password123",
			UserPrivileges.Player | UserPrivileges.Supporter | UserPrivileges.Moderator, ct);
		var token = await SignInAsync(factory, "mod_422", "password123", ct);

		using var anonClient = factory.CreateApiClient();
		var loginResponse = await anonClient.PostAsJsonAsync("/v1/auth/login", new { }, ct);
		var loginJson = await ReadJsonAsync(loginResponse, ct);

		using var modClient = factory.CreateApiClient(token);
		var createUserResponse = await modClient.PostAsJsonAsync("/v1/users",
			new { username = "short_pw", password = "123" }, ct);
		var createUserJson = await ReadJsonAsync(createUserResponse, ct);

		using var _ = new AssertionScope();
		loginResponse.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
		AssertErrorEnvelope(loginJson, expectedCode: 422, expectedErrorCode: "invalid", factory.Clock.GetUtcNow());

		createUserResponse.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
		AssertErrorEnvelope(createUserJson, expectedCode: 422, expectedErrorCode: "passwordTooShort",
			factory.Clock.GetUtcNow());
	}

	internal static async Task<string> SignInAsync(BasilRestFactory factory, string username, string password,
		CancellationToken ct)
	{
		using var client = factory.CreateApiClient();
		var response = await client.PostAsJsonAsync("/v1/auth/login", new { username, password }, ct);
		response.EnsureSuccessStatusCode();
		var json = await ReadJsonAsync(response, ct);
		return json.GetProperty("data").GetProperty("token").GetString()!;
	}

	internal static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
	{
		response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");
		var raw = await response.Content.ReadAsStringAsync(ct);
		using var doc = JsonDocument.Parse(raw);
		return doc.RootElement.Clone();
	}

	private static void AssertEnvelopeShape(JsonElement json, bool expectedSuccess, int expectedCode,
		DateTimeOffset expectedTimestamp)
	{
		json.ValueKind.Should().Be(JsonValueKind.Object);
		var names = json.EnumerateObject().Select(p => p.Name).ToArray();
		names.Should().BeEquivalentTo(EnvelopeKeys);
		json.GetProperty("success").GetBoolean().Should().Be(expectedSuccess);
		json.GetProperty("code").GetInt32().Should().Be(expectedCode);
		json.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
		json.GetProperty("timestamp").GetDateTimeOffset().Should().Be(expectedTimestamp);
	}

	private static void AssertErrorEnvelope(JsonElement json, int expectedCode, string expectedErrorCode,
		DateTimeOffset expectedTimestamp)
	{
		AssertEnvelopeShape(json, expectedSuccess: false, expectedCode: expectedCode, expectedTimestamp);
		json.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null);
		json.GetProperty("meta").ValueKind.Should().Be(JsonValueKind.Null);
		var errors = json.GetProperty("errors");
		errors.ValueKind.Should().Be(JsonValueKind.Object);
		errors.EnumerateObject().Select(property => property.Name).Should().Equal("code");
		errors.GetProperty("code").GetString().Should().Be(expectedErrorCode);
	}
}