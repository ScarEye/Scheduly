using Microsoft.AspNetCore.Mvc;

namespace Scheduly.Employee.Api;

[ApiController]
[Route("api/employees")]
public sealed class StatusController : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Get() => Ok(new { service = "employee" });
}