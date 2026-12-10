using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Employee.Application;

namespace Scheduly.Employee.Infrastructure.Identity;

public sealed class IdentityInvitationClient(HttpClient http, IConfiguration configuration, TimeProvider time) : IIdentityInvitations
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<Result<Guid>> InviteAsync(string email, string name, Guid businessId, CancellationToken cancellationToken)
    {
        try
        {
            var token = await GetTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, "internal/invitations");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = JsonContent.Create(new { email, displayName = name, businessId }, options: Json);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Result<Guid>.Fail(FailureCodes.Dependency, "Identity did not send the invitation.");
            }

            var payload = await response.Content.ReadFromJsonAsync<InvitePayload>(Json, cancellationToken);
            if (payload is null || payload.UserId == Guid.Empty)
            {
                return Result<Guid>.Fail(FailureCodes.Dependency, "Identity did not send the invitation.");
            }

            return Result<Guid>.Success(payload.UserId);
        }
        catch (HttpRequestException)
        {
            return Result<Guid>.Fail(FailureCodes.Dependency, "Identity did not send the invitation.");
        }
        catch (InvalidOperationException exception)
        {
            return Result<Guid>.Fail(FailureCodes.Dependency, exception.Message);
        }
    }

    private async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is not null && time.GetUtcNow() < _expires)
        {
            return _token;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is not null && time.GetUtcNow() < _expires)
            {
                return _token;
            }

            var clientId = configuration["Identity:ClientId"] ?? "employee";
            var secret = configuration["Identity:ClientSecret"];
            var scope = configuration["Identity:InviteScope"] ?? "identity.invitations.send";
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("Identity:ClientSecret is required.");
            }

            using var response = await http.PostAsJsonAsync(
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

            _token = payload.AccessToken;
            _expires = time.GetUtcNow().AddSeconds(Math.Max(30, payload.ExpiresIn - 30));
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record TokenPayload(string AccessToken, int ExpiresIn);

    private sealed record InvitePayload(Guid UserId);
}
