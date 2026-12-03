namespace JwtAuth.Domain.Game;

public sealed class GameRuleException : Exception
{
    public GameRuleException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
