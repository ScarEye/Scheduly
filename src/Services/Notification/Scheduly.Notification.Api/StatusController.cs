using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Notification.Api;

[ApiController]
[Route("api/notifications")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "notification" });
}