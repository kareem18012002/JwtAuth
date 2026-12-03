namespace JwtAuth.Domain.Game;

public sealed record GameEvent(
    Guid Id,
    Guid GameId,
    int Round,
    GamePhase Phase,
    string Type,
    Guid ActorPlayerId,
    Guid? TargetPlayerId,
    DateTime CreatedAtUtc);
