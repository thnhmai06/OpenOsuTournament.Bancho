using System.Text.Json.Serialization;
using Basil.Domain.Content;
using Basil.Shared.Utilities;

namespace Basil.Application.Shared.Settings;

public sealed record ServerSettings
{
	public GeneralSettings General { get; init; } = new();

	public Locks Locks
	{
		get;
		init => field = value.ThrowIfInvalid();
	} = Locks.Beatmapsets;

	public SessionSettings Sessions { get; init; } = new();

	public RateLimitSettings RateLimits { get; init; } = new();

	public UploadSettings Uploads { get; init; } = new();

	public BeatmapSettings Beatmaps { get; init; } = new();

	public MultiplayerSettings Multiplayer { get; init; } = new();

	public RoomsSettings Rooms { get; init; } = new();

	public BotSettings Bot { get; init; } = new();

	public CorsSettings Cors { get; init; } = new();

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

	public sealed record GeneralSettings
	{
		public string? Motd
		{
			get;
			init => field = value?.ThrowIfHasNul();
		}
	}

	public sealed record SessionSettings
	{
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

		public int Count { get; }

		public TimeSpan Window { get; }
	}

	public sealed record RateLimitSettings
	{
		public LoginLimitSettings Login { get; init; } = new();

		public RegistrationLimitSettings Registration { get; init; } = new();

		/// <summary>Requests per window of one open osu! client's own poll, counted per session.</summary>
		public Limit Poll { get; init; } = new(1200, TimeSpan.FromMinutes(1));

		/// <summary>Gameplay, rooms, accounts and every change through the HTTP API, counted once per request.</summary>
		public Limit Actions { get; init; } = new(120, TimeSpan.FromMinutes(1));

		/// <summary>Listings, searches and leaderboards.</summary>
		public Limit Reads { get; init; } = new(300, TimeSpan.FromMinutes(1));

		/// <summary>Chat messages, including <c>!mp</c> commands.</summary>
		public Limit Chat { get; init; } = new(10, TimeSpan.FromSeconds(5));

		public UploadLimitSettings Uploads { get; init; } = new();

		public StreamLimitSettings Streams { get; init; } = new();

		/// <summary>The factor of every per-user allowance but the poll for an account with the Tournament privilege.</summary>
		public int TournamentMultiplier
		{
			get;
			init => field = Positive(value);
		} = 4;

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
		public int InteractiveConcurrency
		{
			get;
			init => field = Positive(value);
		} = 256;

		public int ListingConcurrency
		{
			get;
			init => field = Positive(value);
		} = 32;

		public int ScoresConcurrency
		{
			get;
			init => field = Positive(value);
		} = 32;

		public int UploadConcurrency
		{
			get;
			init => field = Positive(value);
		} = 8;

		public int LiveConcurrency
		{
			get;
			init => field = Positive(value);
		} = 1024;

		public int AssetConcurrency
		{
			get;
			init => field = Positive(value);
		} = 64;

		public double HardShedAbove
		{
			get;
			init => field = Fraction(value);
		} = 0.9;

		public TimeSpan BusyRetryAfter
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(5);
	}

	public sealed record LoginLimitSettings
	{
		public int MaxAttempts
		{
			get;
			init => field = Positive(value);
		} = 5;

		public TimeSpan Window
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromMinutes(15);

		public TimeSpan Lockout
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromMinutes(15);
	}

	public sealed record RegistrationLimitSettings
	{
		public Limit PerServer { get; init; } = new(100, TimeSpan.FromHours(1));
	}

	public sealed record UploadSettings
	{
		public long OszMaxSize
		{
			get;
			init => field = Positive(value);
		} = 100L * 1024 * 1024;

		public long ScreenshotMaxSize
		{
			get;
			init => field = Positive(value);
		} = 10L * 1024 * 1024;

		public long MenuImageMaxSize
		{
			get;
			init => field = Positive(value);
		} = 10L * 1024 * 1024;

		public int ScreenshotMaxSide
		{
			get;
			init => field = Positive(value);
		} = 8192;

		public long AvatarMaxSize
		{
			get;
			init => field = Positive(value);
		} = 5L * 1024 * 1024;

		public int AvatarMaxSide
		{
			get;
			init => field = Positive(value);
		} = 4096;
	}

	public sealed record BeatmapSettings
	{
		public TimeSpan PerformanceTimeout
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(30);

		public TimeSpan ScoreWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(5);

		public TimeSpan BeatmapWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(10);
	}

	public sealed record MultiplayerSettings
	{
		public RoundSettings Rounds { get; init; } = new();
	}

	public sealed record RoomsSettings
	{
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
		public TimeSpan ScoreWait
		{
			get;
			init => field = Positive(value);
		} = TimeSpan.FromSeconds(10);
	}

	public sealed record BotSettings
	{
		public string CommandPrefix
		{
			get;
			init => field = string.IsNullOrWhiteSpace(value)
				? throw new ArgumentException("The prefix must not be empty.", nameof(value))
				: value;
		} = "!";
	}

	public sealed record CorsSettings
	{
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
		public Uri? Url
		{
			get;
			init => field = value is null || value.IsHttp() ? value : throw new InvalidAddressException();
		}

		public ContentReference? Image { get; init; }
	}
}