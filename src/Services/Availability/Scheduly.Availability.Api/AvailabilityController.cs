using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.Availability.Application;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Web;

namespace Scheduly.Availability.Api;

[ApiController]
[Authorize]
[Route("api/availability")]
public sealed class AvailabilityController(QueryAvailability query) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] Guid serviceId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid? employeeId,
        [FromQuery] int? durationMinutes,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("business_id")?.Value, out var businessId))
        {
            return Problem(detail: "No business is selected.", statusCode: StatusCodes.Status404NotFound, title: FailureCodes.NotFound);
        }

        var result = await query.ExecuteAsync(
            new AvailabilityQuery(businessId, serviceId, date, employeeId, durationMinutes),
            cancellationToken);
        return ApiResults.From(this, result, Ok);
    }
}

[ApiController]
[Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "AvailabilityRead")]
[Route("internal/businesses/{businessId:guid}/availability")]
public sealed class InternalAvailabilityController(QueryAvailability query) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(
        Guid businessId,
        [FromQuery] Guid serviceId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid? employeeId,
        [FromQuery] int? durationMinutes,
        CancellationToken cancellationToken)
    {
        var result = await query.ExecuteAsync(
            new AvailabilityQuery(businessId, serviceId, date, employeeId, durationMinutes),
            cancellationToken);
        return ApiResults.From(this, result, Ok);
    }
}
