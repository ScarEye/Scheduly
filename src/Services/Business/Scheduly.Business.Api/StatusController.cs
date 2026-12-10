using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Business.Api;

[ApiController]
[Route("api/businesses")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "business" });
}