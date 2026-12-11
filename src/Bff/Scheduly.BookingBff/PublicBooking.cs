using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Scheduly.BuildingBlocks.Web;
using StackExchange.Redis;

namespace Scheduly.BookingBff;

public interface IBookingRateLimiter
{
    Task<bool> AllowAsync(string clientIp, string slug, CancellationToken cancellationToken);
}

public sealed class RedisBookingRateLimiter(IConnectionMultiplexer redis, IConfiguration configuration) : IBookingRateLimiter
{
    public async Task<bool> AllowAsync(string clientIp, string slug, CancellationToken cancellationToken)
    {
        var limit = Read("PublicBookingPermitLimit", 20);
        var window = TimeSpan.FromSeconds(Read("WindowSeconds", 60));
        var database = redis.GetDatabase();
        var ipAllowed = await HitAsync(database, $"rl:booking:ip:{clientIp}", limit, window);
        var slugAllowed = await HitAsync(database, $"rl:booking:slug:{slug.Trim().ToLowerInvariant()}", limit, window);
        return ipAllowed && slugAllowed;
    }

    private static async Task<bool> HitAsync(IDatabase database, string key, int limit, TimeSpan window)
    {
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

public sealed class PublicBooking(IHttpClientFactory clients, IConfiguration configuration, TimeProvider time, IBookingRateLimiter rateLimiter)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> _tokens = [];

    public async Task<ProxyResult> GetBusinessAsync(string slug, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(slug, cancellationToken);
        if (resolved.Error is ProxyResult error)
        {
            return error;
        }

        return new ProxyResult(true, StatusCodes.Status200OK, resolved.Body!, "application/json", null);
    }

    public async Task<ProxyResult> GetServicesAsync(string slug, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(slug, cancellationToken);
        if (resolved.Error is ProxyResult error)
        {
            return error;
        }

        var call = await SendAsync(HttpMethod.Get, "catalog", "catalog.services.read", $"internal/businesses/{resolved.BusinessId:D}/services", null, null, cancellationToken);
        if (!call.Ok)
        {
            return call;
        }

        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.Body) ? "[]" : call.Body);
        var active = document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray()
                .Where(item => item.TryGetProperty("active", out var flag) && flag.ValueKind == JsonValueKind.True)
                .Select(item => item.GetRawText())
                .ToArray()
            : [];
        return new ProxyResult(true, StatusCodes.Status200OK, "[" + string.Join(',', active) + "]", "application/json", null);
    }

    public async Task<ProxyResult> GetEmployeesAsync(string slug, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(slug, cancellationToken);
        if (resolved.Error is ProxyResult error)
        {
            return error;
        }

        var call = await SendAsync(HttpMethod.Get, "employee", "employee.directory.read", $"internal/businesses/{resolved.BusinessId:D}/employees", null, null, cancellationToken);
        if (!call.Ok)
        {
            return call;
        }

        var employees = JsonSerializer.Deserialize<List<EmployeePayload>>(call.Body, Json) ?? [];
        var visible = employees.Where(employee => employee.Active).Select(employee => new { id = employee.Id, name = employee.Name }).ToArray();
        return new ProxyResult(true, StatusCodes.Status200OK, JsonSerializer.Serialize(visible, Json), "application/json", null);
    }

    public async Task<ProxyResult> CreateAsync(string slug, string clientIp, string idempotencyKey, string body, CancellationToken cancellationToken)
    {
        using var activity = SchedulyActivity.Source.StartActivity("booking.create", ActivityKind.Internal);
        activity?.SetTag("booking.slug", slug);
        try
        {
            if (!await rateLimiter.AllowAsync(clientIp, slug, cancellationToken))
            {
                return Problem(StatusCodes.Status429TooManyRequests, "rate_limited", "Too many booking attempts. Try again later.");
            }
        }
        catch (RedisException)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "dependency", "Booking could not be submitted.");
        }

        var resolved = await ResolveAsync(slug, cancellationToken);
        if (resolved.Error is ProxyResult error)
        {
            return error;
        }

        return await SendAsync(
            HttpMethod.Post,
            "appointment",
            "appointment.guest",
            $"internal/businesses/{resolved.BusinessId:D}/appointments",
            body,
            idempotencyKey,
            cancellationToken);
    }

    public Task<ProxyResult> GetAppointmentAsync(string token, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, "appointment", "appointment.guest", "internal/guest/appointments", null, null, cancellationToken, token);

    public Task<ProxyResult> CancelAsync(string token, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, "appointment", "appointment.guest", "internal/guest/appointments/cancel", string.Empty, null, cancellationToken, token);

    public Task<ProxyResult> RescheduleAsync(string token, string body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, "appointment", "appointment.guest", "internal/guest/appointments/reschedule", body, null, cancellationToken, token);

    private async Task<ResolvedBusiness> ResolveAsync(string slug, CancellationToken cancellationToken)
    {
        var call = await SendAsync(HttpMethod.Get, "business", "business.profile.read", $"internal/businesses/by-slug/{Uri.EscapeDataString(slug)}", null, null, cancellationToken);
        if (!call.Ok)
        {
            if (call.StatusCode == StatusCodes.Status404NotFound)
            {
                return new ResolvedBusiness(null, null, Problem(StatusCodes.Status404NotFound, "not_found", "Business was not found."));
            }

            return new ResolvedBusiness(null, null, call);
        }

        var business = JsonSerializer.Deserialize<BusinessPayload>(call.Body, Json);
        if (business is null)
        {
            return new ResolvedBusiness(null, null, Problem(StatusCodes.Status503ServiceUnavailable, "dependency", "Booking could not be loaded."));
        }

        if (string.Equals(business.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
        {
            return new ResolvedBusiness(null, null, Problem(StatusCodes.Status403Forbidden, "forbidden", "This business is suspended."));
        }

        if (!business.AcceptsBookings)
        {
            return new ResolvedBusiness(null, null, Problem(StatusCodes.Status403Forbidden, "forbidden", "This business is not accepting bookings."));
        }

        return new ResolvedBusiness(business.BusinessId, call.Body, null);
    }

    private async Task<ProxyResult> SendAsync(
        HttpMethod method,
        string clientName,
        string scope,
        string path,
        string? body,
        string? idempotencyKey,
        CancellationToken cancellationToken,
        string? appointmentToken = null)
    {
        try
        {
            var token = await TokenAsync(scope, cancellationToken);
            var client = clients.CreateClient(clientName);
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (Activity.Current is Activity activity)
            {
                var flags = activity.Recorded ? "01" : "00";
                request.Headers.TryAddWithoutValidation(
                    "traceparent",
                    $"00-{activity.TraceId.ToHexString()}-{activity.SpanId.ToHexString()}-{flags}");
            }
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            }

            if (!string.IsNullOrWhiteSpace(appointmentToken))
            {
                request.Headers.TryAddWithoutValidation("Appointment-Token", appointmentToken);
            }

            if (body is not null && method != HttpMethod.Get)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/json";
            if (response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
            {
                return new ProxyResult(true, (int)response.StatusCode, responseBody, contentType, null);
            }

            return Problem(StatusCodes.Status503ServiceUnavailable, "dependency", "Booking could not be loaded.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "dependency", "Booking could not be loaded.");
        }
    }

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

    private static ProxyResult Problem(int status, string title, string detail)
    {
        var body = JsonSerializer.Serialize(new { title, status, detail }, Json);
        return new ProxyResult(false, status, body, "application/problem+json", detail);
    }

    private sealed record ResolvedBusiness(Guid? BusinessId, string? Body, ProxyResult? Error);

    private sealed record BusinessPayload(Guid BusinessId, string? Status, bool AcceptsBookings);

    private sealed record EmployeePayload(Guid Id, string? Name, bool Active);

    private sealed record TokenPayload(string AccessToken, int ExpiresIn);
}
