using System.Security.Claims;
using System.Text;
using ClaimsDesk.Shared.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClaimsDesk.Documents.Api.Intake;

// Documents that arrive by email or folder have no signed-in person behind them. The service signs a
// short token for the "intake" account instead, so the Claims service still sees a named, audited caller.
public sealed class ServiceTokens(IOptions<JwtOptions> options, TimeProvider clock)
{
    public string IssueForIntake()
    {
        var jwt = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var claims = new List<Claim>
        {
            new("sub", IntakeIdentity.Id), new("email", IntakeIdentity.Email),
            new("name", "Document intake"), new("role", Roles.Biller)
        };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now, NotBefore = now, Expires = now.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)), SecurityAlgorithms.HmacSha256)
        });
    }
}