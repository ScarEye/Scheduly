using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.Appointment.Application;
using Scheduly.BuildingBlocks.Web;

namespace Scheduly.Appointment.Api;

[ApiController]
[Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "AppointmentBlocksRead")]
[Route("internal/businesses/{businessId:guid}/employees/{employeeId:guid}/blocked-ranges")]
public sealed class BlockedRangesController(ListBlockedRanges blockedRanges) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid businessId, Guid employeeId, [FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, CancellationToken cancellationToken)
    {
        var result = await blockedRanges.ExecuteAsync(businessId, employeeId, from, to, cancellationToken);
        return ApiResults.From(this, result, windows => Ok(windows.Select(window => new BlockedRangeResponse(window.Start, window.End))));
    }

    [HttpGet("snapshot")]
    public async Task<IActionResult> Snapshot(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var result = await blockedRanges.SnapshotAsync(businessId, employeeId, cancellationToken);
        return ApiResults.From(this, result, rows => Ok(rows.Select(row => new BlockSnapshotResponse(row.AppointmentId, row.Start, row.End))));
    }

    public sealed record BlockedRangeResponse(DateTimeOffset Start, DateTimeOffset End);

    public sealed record BlockSnapshotResponse(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End);
}
