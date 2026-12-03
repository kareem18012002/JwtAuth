namespace JwtAuth.Domain.Game;

public sealed record NightResolution(
    Guid? EliminatedPlayerId,
    GameRole? RevealedRole,
    bool GameEnded,
    GameTeam? WinnerTeam);

public sealed record VoteResolution(
    Guid? EliminatedPlayerId,
    bool GameEnded,
    GameTeam? WinnerTeam);

public sealed record VoteSnapshot(
    IReadOnlyDictionary<Guid, int> Tallies,
    IReadOnlyList<Guid> VotedPlayerIds);

public sealed record NightActionResult(
    bool AllActionsSubmitted,
    bool? TargetIsMafia = null);
