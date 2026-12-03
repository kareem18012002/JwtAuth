namespace JwtAuth.Domain.Game;

public sealed record GameRoleDistribution
{
    public int MafiaDivisor { get; init; } = 4;
    public int MinimumMafia { get; init; } = 1;
    public int SpecialRolesMinimumPlayers { get; init; } = 6;
    public bool IncludeDoctor { get; init; } = true;
    public bool IncludeDetective { get; init; } = true;

    internal void Validate()
    {
        if (MafiaDivisor < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MafiaDivisor), "Mafia divisor must be at least one.");
        }

        if (MinimumMafia < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MinimumMafia), "At least one Mafia role is required.");
        }

        if (SpecialRolesMinimumPlayers < 5)
        {
            throw new ArgumentOutOfRangeException(nameof(SpecialRolesMinimumPlayers), "Special roles can start at five players or more.");
        }
    }
}
