using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace Scheduly.BuildingBlocks.Web;

public static class SchedulyAuthentication
{
    public const string UserScheme = "Bearer";
    public const string InternalScheme = "Internal";

    public static IServiceCollection AddSchedulyAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Jwt");
        var signingKey = section["SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
        }

        var issuer = Required(section, "Issuer");
        var audience = Required(section, "Audience");
        var internalAudience = Required(section, "InternalAudience");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = UserScheme;
                options.DefaultChallengeScheme = UserScheme;
            })
            .AddJwtBearer(UserScheme, options => Configure(options, issuer, audience, key))
            .AddJwtBearer(InternalScheme, options => Configure(options, issuer, internalAudience, key));

        services.AddAuthorization();
        return services;
    }

    private static void Configure(JwtBearerOptions options, string issuer, string audience, SecurityKey key)
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "sub",
            RoleClaimType = "role",
        };
    }

    private static string Required(IConfiguration section, string name)
    {
        var value = section[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Jwt:{name} is required.");
        }

        return value;
    }
}
