using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Availability.Api;

[ApiController]
[Route("api/availability")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "availability" });
}