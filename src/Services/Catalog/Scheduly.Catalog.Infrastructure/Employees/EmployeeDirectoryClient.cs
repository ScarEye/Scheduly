using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Http;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Catalog.Application;

namespace Scheduly.Catalog.Infrastructure.Employees;

public sealed class EmployeeDirectoryClient(HttpClient http, IHttpClientFactory clients, IConfiguration configuration, TimeProvider time) : IEmployeeDirectory
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<Result<EmployeeDirectoryEntry>> FindAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        try
        {
            var token = await GetTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, $"internal/businesses/{businessId}/employees/{employeeId}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return Result<EmployeeDirectoryEntry>.Fail(FailureCodes.NotFound, "Employee was not found.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Result<EmployeeDirectoryEntry>.Fail(FailureCodes.Dependency, "Employee directory did not respond.");
            }

            var payload = await response.Content.ReadFromJsonAsync<EmployeePayload>(Json, cancellationToken);
            if (payload is null || payload.Id == Guid.Empty)
            {
                return Result<EmployeeDirectoryEntry>.Fail(FailureCodes.Dependency, "Employee directory did not respond.");
            }

            return Result<EmployeeDirectoryEntry>.Success(new EmployeeDirectoryEntry(payload.Id, payload.Active));
        }
        catch (HttpRequestException)
        {
            return Result<EmployeeDirectoryEntry>.Fail(FailureCodes.Dependency, "Employee directory did not respond.");
        }
        catch (InvalidOperationException exception)
        {
            return Result<EmployeeDirectoryEntry>.Fail(FailureCodes.Dependency, exception.Message);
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

            var clientId = configuration["Identity:ClientId"] ?? "catalog";
            var secret = configuration["Identity:ClientSecret"];
            var scope = configuration["Identity:Scope"] ?? "employee.directory.read";
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("Identity client settings are required.");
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

    private sealed record EmployeePayload(Guid Id, bool Active);
}
