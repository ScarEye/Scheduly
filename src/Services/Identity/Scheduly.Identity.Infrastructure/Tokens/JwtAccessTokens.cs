using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Scheduly.Identity.Application.Accounts;

namespace Scheduly.Identity.Infrastructure.Tokens;

public sealed class JwtAccessTokens(IConfiguration configuration) : IAccessTokens
{
    public int AccessTokenSeconds => ReadInt("AccessTokenMinutes", 15) * 60;

    public int InternalTokenSeconds => ReadInt("InternalTokenMinutes", 5) * 60;

    public TimeSpan RefreshLifetime => TimeSpan.FromDays(ReadInt("RefreshTokenDays", 14));

    public string CreateUserToken(UserTokenSubject subject, DateTimeOffset now)
    {
        var claims = new List<Claim>
        {
            new("sub", subject.UserId.ToString()),
            new("email", subject.Email),
        };

        if (!string.IsNullOrWhiteSpace(subject.Role))
        {
            claims.Add(new Claim("role", subject.Role));
        }

        if (subject.BusinessId is Guid businessId)
        {
            claims.Add(new Claim("business_id", businessId.ToString()));
        }

        if (subject.MembershipId is Guid membershipId)
        {
            claims.Add(new Claim("membership_id", membershipId.ToString()));
        }

        return Write(claims, Audience(), now, now.AddSeconds(AccessTokenSeconds));
    }

    public string CreateInternalToken(string clientId, string scope, DateTimeOffset now)
    {
        var claims = new List<Claim>
        {
            new("sub", clientId),
            new("scope", scope),
        };

        return Write(claims, Required("InternalAudience"), now, now.AddSeconds(InternalTokenSeconds));
    }

    private string Write(IEnumerable<Claim> claims, string audience, DateTimeOffset notBefore, DateTimeOffset expires)
    {
        var token = new JwtSecurityToken(
            issuer: Required("Issuer"),
            audience: audience,
            claims: claims,
            notBefore: notBefore.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(SigningKey(), SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string Audience() => Required("Audience");

    private SymmetricSecurityKey SigningKey()
    {
        var value = Required("SigningKey");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(value));
    }

    private string Required(string name)
    {
        var value = configuration[$"Jwt:{name}"];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Jwt:{name} is required.");
        }

        return value;
    }

    private int ReadInt(string name, int fallback)
    {
        var value = configuration[$"Jwt:{name}"];
        return int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
    }
}
