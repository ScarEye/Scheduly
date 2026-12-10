using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Scheduly.Availability.Infrastructure;

public sealed class InternalTokens(IHttpClientFactory clients, IConfiguration configuration, TimeProvider time) : IInternalTokens
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> _cache = [];

    public async Task<string> GetAsync(string scope, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(scope, out var cached) && time.GetUtcNow() < cached.Expires)
        {
            return cached.Token;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(scope, out cached) && time.GetUtcNow() < cached.Expires)
            {
                return cached.Token;
            }

            var clientId = configuration["Identity:ClientId"] ?? "availability";
            var secret = configuration["Identity:ClientSecret"];
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("Identity:ClientSecret is required.");
            }

            var tokenClient = clients.CreateClient("identity");
            using var response = await tokenClient.PostAsJsonAsync(
                "internal/tokens",
                new { clientId, clientSecret = secret, scope },
                Json,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Identity did not issue an internal token.");
            }

            var payload = await response.Content.ReadFromJsonAsync<TokenPayload>(Json, cancellationToken);
            if (payload is null || string.IsNullOrWhiteSpace(payload.AccessToken))
            {
                throw new InvalidOperationException("Identity did not issue an internal token.");
            }

            var token = payload.AccessToken;
            _cache[scope] = (token, time.GetUtcNow().AddSeconds(Math.Max(30, payload.ExpiresIn - 30)));
            return token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record TokenPayload(string AccessToken, int ExpiresIn);
}
