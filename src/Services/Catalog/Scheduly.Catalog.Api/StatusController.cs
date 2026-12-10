using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Catalog.Api;

[ApiController]
[Route("api/services")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "catalog" });
}