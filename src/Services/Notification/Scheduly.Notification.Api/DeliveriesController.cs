using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.Notification.Application;

namespace Scheduly.Notification.Api;

[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class DeliveriesController(ListAppointmentDeliveries deliveries) : ControllerBase
{
    [HttpGet("appointments/{appointmentId:guid}")]
    public async Task<IActionResult> List(Guid appointmentId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("business_id")?.Value, out var businessId))
        {
            return Problem(detail: "No business is selected.", statusCode: StatusCodes.Status404NotFound, title: "not_found");
        }

        var rows = await deliveries.ExecuteAsync(businessId, appointmentId, cancellationToken);
        return Ok(rows);
    }
}
