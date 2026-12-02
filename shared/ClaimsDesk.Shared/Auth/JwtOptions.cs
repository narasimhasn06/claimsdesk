namespace ClaimsDesk.Shared.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "claimsdesk";
    public string Audience { get; set; } = "claimsdesk-api";
    public string SigningKey { get; set; } = "";       // user-secrets or environment only
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenHours { get; set; } = 8;    // absolute session limit
}