using JwtAuth.Domain.Game;

namespace JwtAuth.Application.Configuration;

public sealed class GameOptions
{
    public const string SectionName = "Game";

    public int MinimumPlayers { get; set; } = 5;
    public int MaximumPlayers { get; set; } = 12;
    public int NightSeconds { get; set; } = 45;
    public int DayResultsSeconds { get; set; } = 10;
    public int DiscussionSeconds { get; set; } = 120;
    public int VotingSeconds { get; set; } = 45;
    public int ReconnectGraceSeconds { get; set; } = 60;
    public int ChatMaximumLength { get; set; } = 500;
    public int ChatMessagesPerWindow { get; set; } = 5;
    public int ChatRateWindowSeconds { get; set; } = 10;
    public bool RevealEliminatedRole { get; set; } = true;
    public bool PreventConsecutiveDoctorProtection { get; set; } = true;
    public RoleDistributionOptions Roles { get; set; } = new();

    public GameRoleDistribution ToRoleDistribution() => new()
    {
        MafiaDivisor = Roles.MafiaDivisor,
        MinimumMafia = Roles.MinimumMafia,
        SpecialRolesMinimumPlayers = Roles.SpecialRolesMinimumPlayers,
        IncludeDoctor = Roles.IncludeDoctor,
        IncludeDetective = Roles.IncludeDetective
    };
}

public sealed class RoleDistributionOptions
{
    public int MafiaDivisor { get; set; } = 4;
    public int MinimumMafia { get; set; } = 1;
    public int SpecialRolesMinimumPlayers { get; set; } = 6;
    public bool IncludeDoctor { get; set; } = true;
    public bool IncludeDetective { get; set; } = true;
}
