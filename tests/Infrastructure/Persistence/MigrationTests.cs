using Basil.Infrastructure.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Basil.Infrastructure.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests(PostgresServer server)
{
	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "issue #18")]
	public async Task MG_01_MigrateAsync_AppliesAllModuleMigrationsOnEmptyDatabase()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);

		var act = async () => await MigrateDatabaseAsync(db.ConnectionString, ct);

		await act.Should().NotThrowAsync();
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_02_MigrateAsync_CreatesUsersTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain(["users", "relationships", "moderation_log"]);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_03_MigrateAsync_CreatesSessionsTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain(["credentials", "sessions"]);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_04_MigrateAsync_CreatesBeatmapsTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain(["beatmapsets", "beatmaps"]);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_05_MigrateAsync_CreatesContentTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain("menu_banners");
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_06_MigrateAsync_CreatesSharedSettingsTable()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain("settings");
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_07_MigrateAsync_CreatesScoresTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain(["scores", "user_stats"]);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_08_MigrateAsync_CreatesMultiplayerTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain(["matches", "rounds", "match_events", "round_scores"]);
	}

	[Fact]
	[Trait("Technique", "EP")]
	[Trait("Story", "I2")]
	[Trait("Source", "database.md")]
	public async Task MG_09_MigrateAsync_CreatesChatTables()
	{
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		var tables = await GetPublicTablesAsync(db.ConnectionString, ct);

		tables.Should().Contain("channels");
	}

	[Fact]
	[Trait("Technique", "ST")]
	[Trait("Story", "I2")]
	[Trait("Source", "release-1.0.md")]
	public async Task MG_10_MigrateAsync_RefusesUnknownAppliedMigration()
	{
		const string unknownMigration = "99999999999999_FutureUnknownMigration";
		var ct = TestContext.Current.CancellationToken;
		await using var db = await server.Postgres.CreateDatabaseAsync(ct);
		await MigrateDatabaseAsync(db.ConnectionString, ct);

		await using (var connection = new NpgsqlConnection(db.ConnectionString))
		{
			await connection.OpenAsync(ct);
			await using var command = connection.CreateCommand();
			command.CommandText =
				"""
				INSERT INTO "__ef_migrations_users" ("migration_id", "product_version")
				VALUES (@id, '11.0.0');
				""";
			command.Parameters.AddWithValue("id", unknownMigration);
			await command.ExecuteNonQueryAsync(ct);
		}

		var act = async () => await MigrateDatabaseAsync(db.ConnectionString, ct);

		var exception = await act.Should().ThrowAsync<InvalidOperationException>();
		exception.Which.Message.Should().Contain("UsersDbContext");
		exception.Which.Message.Should().Contain(unknownMigration);
	}

	private static async Task MigrateDatabaseAsync(string connectionString, CancellationToken ct)
	{
		var services = new ServiceCollection();
		services.AddSingleton(Options.Create(new DatabaseOptions { WriteConnectionString = connectionString }));
		services.AddBasilStorage();

		await using var provider = services.BuildServiceProvider();
		var migrator = provider.GetRequiredService<DatabaseMigrator>();
		await migrator.MigrateAsync(ct);
	}

	private static async Task<HashSet<string>> GetPublicTablesAsync(string connectionString, CancellationToken ct)
	{
		var tables = new HashSet<string>(StringComparer.Ordinal);
		await using var connection = new NpgsqlConnection(connectionString);
		await connection.OpenAsync(ct);
		await using var command = connection.CreateCommand();
		command.CommandText =
			"""
			SELECT table_name
			FROM information_schema.tables
			WHERE table_schema = 'public' AND table_type = 'BASE TABLE';
			""";
		await using var reader = await command.ExecuteReaderAsync(ct);
		while (await reader.ReadAsync(ct))
			tables.Add(reader.GetString(0));
		return tables;
	}
}
