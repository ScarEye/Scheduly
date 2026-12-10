using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Web;

namespace Scheduly.Appointment.Api;

[ApiController]
[Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "AppointmentBlocksRead")]
[Route("internal/businesses/{businessId:guid}/employees/{employeeId:guid}/blocked-ranges")]
public sealed class BlockedRangesController : ControllerBase
{
    [HttpGet]
    public IActionResult Get(Guid businessId, Guid employeeId, [FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to)
    {
        if (businessId == Guid.Empty || employeeId == Guid.Empty || from >= to)
        {
            return Problem(
                detail: "A business, employee, and time range are required.",
                statusCode: StatusCodes.Status400BadRequest,
                title: "validation");
        }

        return Ok(Array.Empty<BlockedRangeResponse>());
    }

    public sealed record BlockedRangeResponse(DateTimeOffset Start, DateTimeOffset End);
}
