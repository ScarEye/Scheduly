using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Http;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Employee.Application;

namespace Scheduly.Employee.Infrastructure.Catalog;

public sealed class CatalogAssignmentClient(HttpClient http, IHttpClientFactory clients, IConfiguration configuration, TimeProvider time) : ICatalogAssignments
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<Result> RemoveEmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        try
        {
            var token = await GetTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"internal/businesses/{businessId}/employees/{employeeId}/assignments/remove");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode
                ? Result.Success()
                : Result.Fail(FailureCodes.Dependency, "Catalog did not remove the employee's assignments.");
        }
        catch (HttpRequestException)
        {
            return Result.Fail(FailureCodes.Dependency, "Catalog did not remove the employee's assignments.");
        }
        catch (InvalidOperationException exception)
        {
            return Result.Fail(FailureCodes.Dependency, exception.Message);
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
            var scope = configuration["Catalog:Scope"] ?? "catalog.assignments.revoke";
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
}
