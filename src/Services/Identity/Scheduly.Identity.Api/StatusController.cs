using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Identity.Api;

[ApiController]
[Route("api/identity")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "identity" });
}