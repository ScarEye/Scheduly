using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Http;

namespace Scheduly.BookingBff;

public sealed record ProxyResult(bool Ok, int StatusCode, string Body, string ContentType, string? Error);

public sealed class PublicAvailability(HttpClient availability, IHttpClientFactory clients, IConfiguration configuration, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> _tokens = [];

    public async Task<ProxyResult> GetAsync(
        string slug,
        Guid serviceId,
        DateOnly date,
        Guid? employeeId,
        int? durationMinutes,
        CancellationToken cancellationToken)
    {
        try
        {
            var businessToken = await TokenAsync("business.profile.read", cancellationToken);
            var businessClient = clients.CreateClient("business");
            using var businessRequest = new HttpRequestMessage(HttpMethod.Get, $"internal/businesses/by-slug/{Uri.EscapeDataString(slug)}");
            businessRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", businessToken);
            using var businessResponse = await businessClient.SendAsync(businessRequest, cancellationToken);
            if (businessResponse.StatusCode == HttpStatusCode.NotFound)
            {
                return new ProxyResult(false, StatusCodes.Status404NotFound, string.Empty, "application/problem+json", "Business was not found.");
            }

            if (!businessResponse.IsSuccessStatusCode)
            {
                return Unavailable();
            }

            var business = await businessResponse.Content.ReadFromJsonAsync<PublicBusinessPayload>(Json, cancellationToken);
            if (business is null)
            {
                return Unavailable();
            }

            if (!business.AcceptsBookings)
            {
                var empty = JsonSerializer.Serialize(
                    new { date = date.ToString("yyyy-MM-dd"), timeZoneId = "", durationMinutes = 0, slots = Array.Empty<object>() },
                    Json);
                return new ProxyResult(true, StatusCodes.Status200OK, empty, "application/json", null);
            }

            return await QueryAsync(business.BusinessId, serviceId, date, employeeId, durationMinutes, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            return Unavailable();
        }
    }

    public Task<ProxyResult> GetByBusinessAsync(
        Guid businessId,
        Guid serviceId,
        DateOnly date,
        Guid? employeeId,
        int? durationMinutes,
        CancellationToken cancellationToken) =>
        QueryAsync(businessId, serviceId, date, employeeId, durationMinutes, cancellationToken);

    private async Task<ProxyResult> QueryAsync(
        Guid businessId,
        Guid serviceId,
        DateOnly date,
        Guid? employeeId,
        int? durationMinutes,
        CancellationToken cancellationToken)
    {
        try
        {
            var availabilityToken = await TokenAsync("availability.slots.read", cancellationToken);
            var path = $"internal/businesses/{businessId:D}/availability?serviceId={serviceId:D}&date={date:yyyy-MM-dd}";
            if (employeeId is Guid employee)
            {
                path += $"&employeeId={employee:D}";
            }

            if (durationMinutes is int duration)
            {
                path += $"&durationMinutes={duration}";
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", availabilityToken);
            using var response = await availability.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/json";
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.BadRequest || response.StatusCode == HttpStatusCode.NotFound)
            {
                return new ProxyResult(true, (int)response.StatusCode, body, contentType, null);
            }

            return Unavailable();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            return Unavailable();
        }
    }

    private static ProxyResult Unavailable() =>
        new(false, StatusCodes.Status503ServiceUnavailable, string.Empty, "application/problem+json", "Availability could not be loaded.");

    private async Task<string> TokenAsync(string scope, CancellationToken cancellationToken)
    {
        if (_tokens.TryGetValue(scope, out var cached) && time.GetUtcNow() < cached.Expires)
        {
            return cached.Token;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_tokens.TryGetValue(scope, out cached) && time.GetUtcNow() < cached.Expires)
            {
                return cached.Token;
            }

            var clientId = configuration["Identity:ClientId"] ?? "booking-bff";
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

            _tokens[scope] = (payload.AccessToken, time.GetUtcNow().AddSeconds(Math.Max(30, payload.ExpiresIn - 30)));
            return payload.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record PublicBusinessPayload(Guid BusinessId, string Slug, bool AcceptsBookings);

    private sealed record TokenPayload(string AccessToken, int ExpiresIn);
}
