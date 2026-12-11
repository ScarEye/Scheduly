using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Scheduly.BookingBff;

[ApiController]
[Route("api/public")]
public sealed class PublicBookingController(PublicAvailability availability, PublicBooking booking) : ControllerBase
{
    [HttpGet("businesses/{slug}")]
    public Task<IActionResult> GetBusiness(string slug, CancellationToken cancellationToken) =>
        WriteAsync(booking.GetBusinessAsync(slug, cancellationToken));

    [HttpGet("businesses/{slug}/services")]
    public Task<IActionResult> GetServices(string slug, CancellationToken cancellationToken) =>
        WriteAsync(booking.GetServicesAsync(slug, cancellationToken));

    [HttpGet("businesses/{slug}/employees")]
    public Task<IActionResult> GetEmployees(string slug, CancellationToken cancellationToken) =>
        WriteAsync(booking.GetEmployeesAsync(slug, cancellationToken));

    [HttpGet("businesses/{slug}/availability")]
    public async Task<IActionResult> GetAvailability(
        string slug,
        [FromQuery] Guid serviceId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid? employeeId,
        [FromQuery] int? durationMinutes,
        CancellationToken cancellationToken)
    {
        var result = await availability.GetAsync(slug, serviceId, date, employeeId, durationMinutes, cancellationToken);
        return Write(result);
    }

    [HttpPost("businesses/{slug}/appointments")]
    public async Task<IActionResult> CreateAppointment(string slug, CancellationToken cancellationToken)
    {
        var key = Request.Headers["Idempotency-Key"].ToString().Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            return Problem(detail: "Idempotency-Key is required.", statusCode: StatusCodes.Status400BadRequest, title: "validation");
        }

        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        var ip = ClientIp();
        return Write(await booking.CreateAsync(slug, ip, key, body, cancellationToken));
    }

    [HttpGet("appointments/{token}")]
    public Task<IActionResult> GetAppointment(string token, CancellationToken cancellationToken) =>
        WriteAsync(booking.GetAppointmentAsync(token, cancellationToken));

    [HttpGet("appointments/{token}/availability")]
    public async Task<IActionResult> AppointmentAvailability(string token, [FromQuery] DateOnly date, CancellationToken cancellationToken)
    {
        var appointment = await booking.GetAppointmentAsync(token, cancellationToken);
        if (!appointment.Ok || appointment.StatusCode != StatusCodes.Status200OK)
        {
            return Write(appointment);
        }

        using var document = JsonDocument.Parse(appointment.Body);
        var root = document.RootElement;
        if (!root.TryGetProperty("businessId", out var businessIdValue)
            || !root.TryGetProperty("serviceId", out var serviceIdValue)
            || !root.TryGetProperty("employeeId", out var employeeIdValue)
            || !businessIdValue.TryGetGuid(out var businessId)
            || !serviceIdValue.TryGetGuid(out var serviceId)
            || !employeeIdValue.TryGetGuid(out var employeeId))
        {
            return Problem(detail: "Availability could not be loaded.", statusCode: StatusCodes.Status503ServiceUnavailable, title: "dependency");
        }

        int? duration = root.TryGetProperty("durationMinutes", out var durationValue) && durationValue.TryGetInt32(out var minutes)
            ? minutes
            : null;
        return Write(await availability.GetByBusinessAsync(businessId, serviceId, date, employeeId, duration, cancellationToken));
    }

    [HttpPost("appointments/{token}/cancel")]
    public Task<IActionResult> Cancel(string token, CancellationToken cancellationToken) =>
        WriteAsync(booking.CancelAsync(token, cancellationToken));

    [HttpPost("appointments/{token}/reschedule")]
    public async Task<IActionResult> Reschedule(string token, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        return Write(await booking.RescheduleAsync(token, body, cancellationToken));
    }

    private async Task<IActionResult> WriteAsync(Task<ProxyResult> call) => Write(await call);

    private IActionResult Write(ProxyResult result)
    {
        if (!result.Ok && string.IsNullOrEmpty(result.Body))
        {
            return Problem(detail: result.Error, statusCode: result.StatusCode, title: result.StatusCode == StatusCodes.Status404NotFound ? "not_found" : "dependency");
        }

        return new ContentResult
        {
            StatusCode = result.StatusCode,
            Content = result.Body,
            ContentType = result.ContentType,
        };
    }

    private string ClientIp()
    {
        var forwarded = Request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',')[0].Trim();
            if (first.Length > 0)
            {
                return first;
            }
        }

        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
