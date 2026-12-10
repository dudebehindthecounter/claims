using System.IdentityModel.Tokens.Jwt;
using Claim = System.Security.Claims.Claim;
using System.Text;
using Claims.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Claims.Api.Auth;

public sealed class JwtSettings
{
    public string Issuer { get; set; } = "claims-api";
    public string Audience { get; set; } = "claims-web";
    public string SigningKey { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 480;

    public SymmetricSecurityKey Key => new(Encoding.UTF8.GetBytes(SigningKey));
}

/// <summary>Demo-grade token issuer: HS256, claims sub/email/name/role. Time comes from the injected TimeProvider.</summary>
public sealed class TokenService(IOptions<JwtSettings> options, TimeProvider time)
{
    public string Issue(User user)
    {
        var s = options.Value;
        var now = time.GetUtcNow().UtcDateTime;
        var token = new JwtSecurityToken(
            s.Issuer,
            s.Audience,
            [
                new Claim("sub", user.Id.ToString()),
                new Claim("email", user.Email),
                new Claim("name", user.DisplayName),
                new Claim("role", user.Role.ToString()),
            ],
            notBefore: now,
            expires: now.AddMinutes(s.LifetimeMinutes),
            signingCredentials: new SigningCredentials(s.Key, SecurityAlgorithms.HmacSha256));
        token.Payload["iat"] = new DateTimeOffset(now).ToUnixTimeSeconds();
        return new JwtSecurityTokenHandler { SetDefaultTimesOnTokenCreation = false }.WriteToken(token);
    }
}
