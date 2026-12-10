using Microsoft.Extensions.Configuration;
using Scheduly.Identity.Application.Accounts;
using StackExchange.Redis;

namespace Scheduly.Identity.Infrastructure.RateLimiting;

public sealed class RedisAuthRateLimiter(IConnectionMultiplexer redis, IConfiguration configuration) : IAuthRateLimiter
{
    public async Task<bool> AllowAsync(string action, string clientKey, CancellationToken cancellationToken)
    {
        var limit = action switch
        {
            "login" => Read("LoginPermitLimit", 10),
            "forgot-password" => Read("ForgotPasswordPermitLimit", 5),
            _ => Read("RegisterPermitLimit", 5),
        };

        var window = TimeSpan.FromSeconds(Read("WindowSeconds", 60));
        var database = redis.GetDatabase();
        var key = $"rl:{action}:{clientKey}";
        var count = await database.StringIncrementAsync(key);
        if (count == 1)
        {
            await database.KeyExpireAsync(key, window);
        }

        return count <= limit;
    }

    private int Read(string name, int fallback)
    {
        var value = configuration[$"RateLimiting:{name}"];
        return int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
    }
}
