using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Appointment.Api;

[ApiController]
[Route("api/appointments")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "appointment" });
}