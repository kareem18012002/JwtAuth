namespace JwtAuth.Domain.Game;

public enum GameRole
{
    Mafia,
    Citizen,
    Doctor,
    Detective
}

public enum GameTeam
{
    Mafia,
    Citizens
}

public enum GamePhase
{
    Lobby,
    Night,
    DayResults,
    DayDiscussion,
    Voting,
    Ended
}
