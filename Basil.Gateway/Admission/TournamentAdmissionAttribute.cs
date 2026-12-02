namespace Basil.Gateway.Admission;

/// <summary>Marks an entry point of tournament multiplayer, where a user with the Tournament privilege has the elevated allowance.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class TournamentAdmissionAttribute : Attribute;
