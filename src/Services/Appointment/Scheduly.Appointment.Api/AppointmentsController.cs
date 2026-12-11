using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.Appointment.Application;
using Scheduly.Appointment.Domain;
using Scheduly.BuildingBlocks.Web;

namespace Scheduly.Appointment.Api;

[ApiController]
[Authorize]
[Route("api/appointments")]
public sealed class AppointmentsController(
    CreateAppointment createAppointment,
    ListAppointments listAppointments,
    GetAppointment getAppointment,
    CancelAppointment cancelAppointment,
    RescheduleAppointment rescheduleAppointment,
    ChangeAppointmentStatus changeStatus) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpPost]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out var actorId, out var owner, out var problem))
        {
            return problem!;
        }

        if (!TryKey(out var key))
        {
            return Validation("Idempotency-Key is required.");
        }

        var raw = await ReadBodyAsync(cancellationToken);
        if (!TryBody<CreateBody>(raw, out var body, out var fingerprint))
        {
            return Validation("Request body must be JSON.");
        }

        var result = await createAppointment.ExecuteAsync(
            new CreateAppointmentCommand(
                businessId,
                body!.EmployeeId,
                body.ServiceId,
                body.Start,
                body.DurationMinutes,
                body.PriceAmountMinor,
                body.OverrideReason,
                body.CustomerName,
                body.CustomerEmail,
                body.CustomerPhone,
                key,
                fingerprint,
                Staff: true,
                actorId,
                owner),
            cancellationToken);
        return ApiResults.From(this, result, view => StatusCode(StatusCodes.Status201Created, view));
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? view,
        [FromQuery] DateOnly? date,
        [FromQuery] Guid? employeeId,
        [FromQuery] Guid? serviceId,
        CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out var actorId, out var owner, out var problem))
        {
            return problem!;
        }

        var result = await listAppointments.ExecuteAsync(
            new ListAppointmentsQuery(businessId, actorId, owner, from, to, view, date, employeeId, serviceId),
            cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out _, out _, out var problem))
        {
            return problem!;
        }

        var result = await getAppointment.ExecuteAsync(businessId, id, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out var actorId, out _, out var problem))
        {
            return problem!;
        }

        var result = await cancelAppointment.ExecuteAsync(businessId, id, actorId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/reschedule")]
    public async Task<IActionResult> Reschedule(Guid id, CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out var actorId, out var owner, out var problem))
        {
            return problem!;
        }

        var raw = await ReadBodyAsync(cancellationToken);
        if (!TryBody<RescheduleBody>(raw, out var body, out _))
        {
            return Validation("Request body must be JSON.");
        }

        var result = await rescheduleAppointment.ExecuteAsync(
            businessId,
            id,
            new RescheduleCommand(body!.Start, body.DurationMinutes, body.PriceAmountMinor, body.OverrideReason, Staff: true, owner ? actorId : actorId),
            cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> Status(Guid id, CancellationToken cancellationToken)
    {
        if (!TryBusiness(out var businessId, out var actorId, out _, out var problem))
        {
            return problem!;
        }

        var raw = await ReadBodyAsync(cancellationToken);
        if (!TryBody<StatusBody>(raw, out var body, out _))
        {
            return Validation("Request body must be JSON.");
        }

        var result = await changeStatus.ExecuteAsync(businessId, id, body!.Status, actorId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    private bool TryBusiness(out Guid businessId, out Guid actorId, out bool owner, out IActionResult? problem)
    {
        businessId = Guid.Empty;
        actorId = Guid.Empty;
        owner = false;
        if (!Guid.TryParse(User.FindFirst("business_id")?.Value, out businessId) || !Guid.TryParse(User.FindFirst("sub")?.Value, out actorId))
        {
            problem = Problem(detail: "No business is selected.", statusCode: StatusCodes.Status404NotFound, title: "not_found");
            return false;
        }

        owner = string.Equals(User.FindFirst("role")?.Value, "BusinessOwner", StringComparison.Ordinal);
        problem = null;
        return true;
    }

    private bool TryKey(out string key)
    {
        key = Request.Headers["Idempotency-Key"].ToString().Trim();
        return !string.IsNullOrWhiteSpace(key);
    }

    private async Task<string> ReadBodyAsync(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private IActionResult Validation(string detail) =>
        Problem(detail: detail, statusCode: StatusCodes.Status400BadRequest, title: "validation");

    private static bool TryBody<T>(string raw, out T? body, out string fingerprint)
        where T : class
    {
        body = null;
        fingerprint = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            fingerprint = IdempotencyPayloads.Fingerprint(raw);
            body = JsonSerializer.Deserialize<T>(raw, Json);
            return body is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public sealed record CreateBody(
        Guid ServiceId,
        Guid? EmployeeId,
        DateTimeOffset Start,
        int? DurationMinutes,
        int? PriceAmountMinor,
        string? OverrideReason,
        string CustomerName,
        string CustomerEmail,
        string? CustomerPhone);

    public sealed record RescheduleBody(DateTimeOffset Start, int? DurationMinutes, int? PriceAmountMinor, string? OverrideReason);

    public sealed record StatusBody(string? Status);
}

[ApiController]
[Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "AppointmentGuest")]
[Route("internal")]
public sealed class GuestAppointmentsController(
    CreateAppointment createAppointment,
    GetGuestAppointment getGuestAppointment,
    CancelGuestAppointment cancelGuestAppointment,
    RescheduleAppointment rescheduleAppointment) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpPost("businesses/{businessId:guid}/appointments")]
    public async Task<IActionResult> Create(Guid businessId, CancellationToken cancellationToken)
    {
        var key = Request.Headers["Idempotency-Key"].ToString().Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            return Problem(detail: "Idempotency-Key is required.", statusCode: StatusCodes.Status400BadRequest, title: "validation");
        }

        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync(cancellationToken);
        AppointmentsController.CreateBody? body;
        string fingerprint;
        try
        {
            fingerprint = IdempotencyPayloads.Fingerprint(raw);
            body = JsonSerializer.Deserialize<AppointmentsController.CreateBody>(raw, Json);
        }
        catch (JsonException)
        {
            body = null;
            fingerprint = string.Empty;
        }

        if (body is null)
        {
            return Problem(detail: "Request body must be JSON.", statusCode: StatusCodes.Status400BadRequest, title: "validation");
        }

        var result = await createAppointment.ExecuteAsync(
            new CreateAppointmentCommand(
                businessId,
                body.EmployeeId,
                body.ServiceId,
                body.Start,
                body.DurationMinutes,
                body.PriceAmountMinor,
                body.OverrideReason,
                body.CustomerName,
                body.CustomerEmail,
                body.CustomerPhone,
                key,
                fingerprint,
                Staff: false,
                ActorUserId: null,
                ActorIsOwner: false),
            cancellationToken);
        return ApiResults.From(this, result, view => StatusCode(StatusCodes.Status201Created, view));
    }

    [HttpGet("guest/appointments")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await getGuestAppointment.ExecuteAsync(Token(), cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("guest/appointments/cancel")]
    public async Task<IActionResult> Cancel(CancellationToken cancellationToken)
    {
        var result = await cancelGuestAppointment.ExecuteAsync(Token(), cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("guest/appointments/reschedule")]
    public async Task<IActionResult> Reschedule(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync(cancellationToken);
        AppointmentsController.RescheduleBody? body;
        try
        {
            body = JsonSerializer.Deserialize<AppointmentsController.RescheduleBody>(raw, Json);
        }
        catch (JsonException)
        {
            body = null;
        }

        if (body is null)
        {
            return Problem(detail: "Request body must be JSON.", statusCode: StatusCodes.Status400BadRequest, title: "validation");
        }

        var result = await rescheduleAppointment.ExecuteGuestAsync(
            Token(),
            new RescheduleCommand(body.Start, body.DurationMinutes, body.PriceAmountMinor, body.OverrideReason, Staff: false, ActorUserId: null),
            cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    private string Token() => Request.Headers["Appointment-Token"].ToString();
}
