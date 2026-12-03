using System.Text.Json.Serialization;
using Basil.Domain.Content;
using Basil.Shared.Utilities;

namespace Basil.Application.Shared.Settings;

public sealed record ServerSettings
{
	/// <summary>General server settings.</summary>
	public GeneralSettings General { get; init; } = new();

	/// <summary>Which areas of the server are locked against the users who act on themselves; the privilege that manages an area passes its lock.</summary>
	public Locks Locks
	{
		get;
		init => field = value.ThrowIfInvalid();
	} = Locks.Beatmapsets;

	/// <summary>How long session records are kept.</summary>
	public SessionSettings Sessions { get; init; } = new();

	/// <summary>Request allowances and the load limits of the server.</summary>
	public RateLimitSettings RateLimits { get; init; } = new();

	/// <summary>Size limits of uploaded files.</summary>
	public UploadSettings Uploads { get; init; } = new();

	/// <summary>How long the server waits for beatmap calculations.</summary>
	public BeatmapSettings Beatmaps { get; init; } = new();

	/// <summary>Multiplayer match settings.</summary>
	public MultiplayerSettings Multiplayer { get; init; } = new();

	/// <summary>Limits on rooms.</summary>
	public RoomsSettings Rooms { get; init; } = new();

	/// <summary>BasilBot settings.</summary>
	public BotSettings Bot { get; init; } = new();

	/// <summary>Which web origins may call the HTTP API from a browser.</summary>
	public CorsSettings Cors { get; init; } = new();

	/// <summary>The icon of the osu! main menu.</summary>
	public MenuIconSettings MenuIcon
	{
		get;
		init => field = value ?? throw new ArgumentNullException(nameof(value));
	} = new();

	private static TimeSpan Positive(TimeSpan value)
	{
		return value > TimeSpan.Zero
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The duration must be positive.");
	}

	private static int Positive(int value)
	{
		return value > 0
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The number must be positive.");
	}

	private static double Fraction(double value)
	{
		return value is > 0 and <= 1
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The load must be above 0 and at most 1.");
	}

	private static long Positive(long value)
	{
		return value > 0
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The number must be positive.");
	}

	/// <summary>General server settings.</summary>
	public sealed record GeneralSettings
	{
		/// <summary>The message of the day shown to players when they sign in; empty or null for none.</summary>
		public string? Motd
		{
			get;
			init => field = value?.ThrowIfHasNul();
		}
	}

	/// <summary>How long session records are kept.</summary>
	public sealed record SessionSettings
	{
		/// <summary>How long an ended session is kept before it is deleted; the default is 90 days.</summary>
		public TimeSpan RetentionPeriod
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromDays(90);
	}

	public sealed record Limit
	{
		public Limit(int count, TimeSpan window)
		{
			Count = Positive(count);
			Window = Positive(window);
		}

		/// <summary>The number of requests allowed in one window.</summary>
		public int Count { get; }

		/// <summary>The length of the window the count applies to.</summary>
		public TimeSpan Window { get; }
	}

	/// <summary>Request allowances and the load limits of the server.</summary>
	public sealed record RateLimitSettings
	{
		/// <summary>Limits on sign-in attempts per account and address.</summary>
		public LoginLimitSettings Login { get; init; } = new();

		/// <summary>Limits on creating accounts.</summary>
		public RegistrationLimitSettings Registration { get; init; } = new();

		/// <summary>Requests per window of one open osu! client's own poll, counted per session.</summary>
		public Limit Poll { get; init; } = new(1200, TimeSpan.FromMinutes(1));

		/// <summary>Gameplay, rooms, accounts and every change through the HTTP API, counted once per request.</summary>
		public Limit Actions { get; init; } = new(120, TimeSpan.FromMinutes(1));

		/// <summary>Listings, searches and leaderboards.</summary>
		public Limit Reads { get; init; } = new(300, TimeSpan.FromMinutes(1));

		/// <summary>Chat messages, including <c>!mp</c> commands.</summary>
		public Limit Chat { get; init; } = new(10, TimeSpan.FromSeconds(5));

		/// <summary>Allowances for uploads.</summary>
		public UploadLimitSettings Uploads { get; init; } = new();

		/// <summary>Allowances for live streams.</summary>
		public StreamLimitSettings Streams { get; init; } = new();

		/// <summary>The factor of every per-user allowance but the poll for an account with the Tournament privilege.</summary>
		public int TournamentMultiplier
		{
			get;
			init => field = Positive(value);
		} = 4;

		/// <summary>How many requests of each kind of work the server serves at once and when it starts refusing work under load.</summary>
		public AdmissionLimitSettings Admission { get; init; } = new();
	}

	public sealed record UploadLimitSettings
	{
		/// <summary>Uploads per window; one runs at a time.</summary>
		public Limit Requests { get; init; } = new(30, TimeSpan.FromMinutes(1));

		/// <summary>Bytes a user may upload in an hour, counted from the declared length of each upload.</summary>
		public long BytesPerHour
		{
			get;
			init => field = Positive(value);
		} = 1L << 30;
	}

	public sealed record StreamLimitSettings
	{
		/// <summary>Live streams a user may open per window.</summary>
		public Limit Opened { get; init; } = new(60, TimeSpan.FromMinutes(1));

		/// <summary>Live streams a user may have open at once.</summary>
		public int Open
		{
			get;
			init => field = Positive(value);
		} = 20;
	}

	public sealed record AdmissionLimitSettings
	{
		/// <summary>Most gameplay, chat, room and account requests the server handles at once; further ones are refused as busy.</summary>
		public int InteractiveConcurrency
		{
			get;
			init => field = Positive(value);
		} = 256;

		/// <summary>Most listing, search and leaderboard requests handled at once; further ones are refused as busy.</summary>
		public int ListingConcurrency
		{
			get;
			init => field = Positive(value);
		} = 32;

		/// <summary>Most score list requests of the osu! client handled at once; further ones are refused as busy.</summary>
		public int ScoresConcurrency
		{
			get;
			init => field = Positive(value);
		} = 32;

		/// <summary>Most uploads handled at once; further ones are refused as busy.</summary>
		public int UploadConcurrency
		{
			get;
			init => field = Positive(value);
		} = 8;

		/// <summary>Most live streams open at once across the server; further ones are refused as busy.</summary>
		public int LiveConcurrency
		{
			get;
			init => field = Positive(value);
		} = 1024;

		/// <summary>Most picture requests handled at once; further ones are refused as busy.</summary>
		public int AssetConcurrency
		{
			get;
			init => field = Positive(value);
		} = 64;

		/// <summary>The server load, above 0 and at most 1, from which work is refused and the server reports itself as shedding; the default is 0.9.</summary>
		public double HardShedAbove
		{
			get;
			init => field = Fraction(value);
		} = 0.9;

		/// <summary>How long a refused client is told to wait before it tries again.</summary>
		public TimeSpan BusyRetryAfter
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(5);
	}

	public sealed record LoginLimitSettings
	{
		/// <summary>Failed sign-in attempts an account may make from one address within the window before it is locked out.</summary>
		public int MaxAttempts
		{
			get;
			init => field = Positive(value);
		} = 5;

		/// <summary>The length of the period in which failed attempts are counted.</summary>
		public TimeSpan Window
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromMinutes(15);

		/// <summary>How long an account is locked out of signing in from that address after too many failed attempts.</summary>
		public TimeSpan Lockout
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromMinutes(15);
	}

	public sealed record RegistrationLimitSettings
	{
		/// <summary>Accounts that may be registered on the whole server per window.</summary>
		public Limit PerServer { get; init; } = new(100, TimeSpan.FromHours(1));
	}

	/// <summary>Size limits of uploaded files.</summary>
	public sealed record UploadSettings
	{
		/// <summary>Largest beatmapset archive (.osz) that can be uploaded, in bytes.</summary>
		public long OszMaxSize
		{
			get;
			init => field = Positive(value);
		} = 100L * 1024 * 1024;

		/// <summary>Largest screenshot that can be uploaded, in bytes.</summary>
		public long ScreenshotMaxSize
		{
			get;
			init => field = Positive(value);
		} = 10L * 1024 * 1024;

		/// <summary>Largest main menu banner or icon picture that can be uploaded, in bytes.</summary>
		public long MenuImageMaxSize
		{
			get;
			init => field = Positive(value);
		} = 10L * 1024 * 1024;

		/// <summary>Largest width or height of an uploaded screenshot, in pixels.</summary>
		public int ScreenshotMaxSide
		{
			get;
			init => field = Positive(value);
		} = 8192;

		/// <summary>Largest avatar that can be uploaded, in bytes.</summary>
		public long AvatarMaxSize
		{
			get;
			init => field = Positive(value);
		} = 5L * 1024 * 1024;

		/// <summary>Largest width or height of an uploaded avatar, in pixels.</summary>
		public int AvatarMaxSide
		{
			get;
			init => field = Positive(value);
		} = 4096;
	}

	/// <summary>How long the server waits for beatmap calculations.</summary>
	public sealed record BeatmapSettings
	{
		/// <summary>How long the server may spend calculating the difficulty or pp of one beatmap or score before it gives up and leaves the values empty.</summary>
		public TimeSpan PerformanceTimeout
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(30);

		/// <summary>How long a score submission waits for its pp before the score is stored without them.</summary>
		public TimeSpan ScoreWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(5);

		/// <summary>How long a request waits for the difficulty of a beatmap that has not been calculated yet.</summary>
		public TimeSpan BeatmapWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(10);
	}

	/// <summary>Multiplayer match settings.</summary>
	public sealed record MultiplayerSettings
	{
		/// <summary>Settings of a round of a match.</summary>
		public RoundSettings Rounds { get; init; } = new();
	}

	/// <summary>Limits on rooms.</summary>
	public sealed record RoomsSettings
	{
		/// <summary>Most open tournament rooms one account may have created at once, from 1 to 1000.</summary>
		public int MaxTournamentRoomsPerAccount
		{
			get;
			init => field = value is >= 1 and <= 1000
				? value
				: throw new ArgumentOutOfRangeException(nameof(value), value, "The number must be from 1 to 1000.");
		} = 32;
	}

	public sealed record RoundSettings
	{
		/// <summary>How long the room waits for the scores of a finished round before it decides the round without the missing ones.</summary>
		public TimeSpan ScoreWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(10);
	}

	/// <summary>BasilBot settings.</summary>
	public sealed record BotSettings
	{
		/// <summary>A command prefix kept for a later version; it must not be empty. BasilBot commands start with <c>!</c> whatever its value.</summary>
		public string CommandPrefix
		{
			get;
			init => field = string.IsNullOrWhiteSpace(value)
				? throw new ArgumentException("The prefix must not be empty.", nameof(value))
				: value;
		} = "!";
	}

	/// <summary>Which web origins may call the HTTP API from a browser.</summary>
	public sealed record CorsSettings
	{
		/// <summary>The web origins, such as <c>https://example.org</c>, whose pages may call the HTTP API from a browser; empty allows none.</summary>
		public string[] AllowedOrigins { get; init; } = [];

		public bool Equals(CorsSettings? other)
		{
			return other is not null && AllowedOrigins.SequenceEqual(other.AllowedOrigins);
		}

		public override int GetHashCode()
		{
			return AllowedOrigins.Length;
		}
	}

	public sealed record MenuIconSettings
	{
		/// <summary>The address the menu icon opens; null for none. It must be an http or https address.</summary>
		public Uri? Url
		{
			get;
			init => field = value is null || value.IsHttp() ? value : throw new InvalidAddressException();
		}

		/// <summary>The picture of the menu icon; null for none.</summary>
		public ContentReference? Image { get; init; }
	}
}