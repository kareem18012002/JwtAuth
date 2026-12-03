namespace JwtAuth.Infrastructure.Configuration;

public sealed class GoogleOptions
{
    public const string SectionName = "Authentication:Google";

    public string ClientId { get; set; } = string.Empty;
}
