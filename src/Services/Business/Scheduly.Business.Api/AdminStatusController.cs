using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Business.Api;

[ApiController]
[Route("api/admin")]
public sealed class AdminStatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "business-admin" });
}