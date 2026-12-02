using Basil.Application.Shared.Settings;
using Basil.Gateway.Admission;

namespace Basil.Gateway.Limits;

public sealed record GatewayLimits
{
	public ServerSettings.Limit Poll { get; init; } = new(1200, TimeSpan.FromMinutes(1));

	public ServerSettings.Limit Actions { get; init; } = new(120, TimeSpan.FromMinutes(1));

	public ServerSettings.Limit Reads { get; init; } = new(300, TimeSpan.FromMinutes(1));

	public ServerSettings.Limit Uploads { get; init; } = new(30, TimeSpan.FromMinutes(1));

	public ServerSettings.Limit StreamsOpened { get; init; } = new(60, TimeSpan.FromMinutes(1));

	/// <summary>Streams a user may have open at once.</summary>
	public int StreamsOpen { get; init; } = 20;

	/// <summary>Bytes a user may upload in an hour, counted from the declared length of each upload.</summary>
	public long UploadBytesPerHour { get; init; } = 1L << 30;

	/// <summary>The factor of every allowance but the poll for an account with the Tournament privilege.</summary>
	public int TournamentMultiplier { get; init; } = 4;

	public int InteractiveConcurrency { get; init; } = 256;

	public int ListingConcurrency { get; init; } = 32;

	public int UploadConcurrency { get; init; } = 8;

	public int LiveConcurrency { get; init; } = 1024;

	public int ScoresConcurrency { get; init; } = 32;

	public int AssetConcurrency { get; init; } = 64;

	/// <summary>The one load from which every class of work is refused and the server reports itself shedding.</summary>
	public double HardShedAbove { get; init; } = 0.9;

	public TimeSpan BusyRetryAfter { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>The allowance a kind of work is counted against.</summary>
	public static Allowance AllowanceOf(WorkClass workClass)
	{
		return workClass switch
		{
			WorkClass.Poll => Allowance.Poll,
			WorkClass.Listing or WorkClass.Scores => Allowance.Reads,
			WorkClass.Upload => Allowance.Uploads,
			WorkClass.Live => Allowance.Streams,
			_ => Allowance.Actions
		};
	}

	public ServerSettings.Limit LimitOf(Allowance allowance)
	{
		return allowance switch
		{
			Allowance.Poll => Poll,
			Allowance.Reads => Reads,
			Allowance.Uploads => Uploads,
			Allowance.Streams => StreamsOpened,
			_ => Actions
		};
	}

	public int ConcurrencyOf(WorkClass workClass)
	{
		return workClass switch
		{
			WorkClass.Listing => ListingConcurrency,
			WorkClass.Upload => UploadConcurrency,
			WorkClass.Live => LiveConcurrency,
			WorkClass.Asset => AssetConcurrency,
			WorkClass.Scores => ScoresConcurrency,
			// A poll shares the cap of interactive work; the two are counted apart.
			_ => InteractiveConcurrency
		};
	}

	public bool Sheds(double load)
	{
		return load >= HardShedAbove;
	}

	public AdmissionHealth HealthAt(double load)
	{
		return Sheds(load) ? AdmissionHealth.Shedding : AdmissionHealth.Healthy;
	}
}
