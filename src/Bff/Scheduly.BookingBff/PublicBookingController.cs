using Microsoft.AspNetCore.Mvc;

namespace Scheduly.BookingBff;

[ApiController]
[Route("api/public")]
public sealed class PublicBookingController(PublicAvailability availability) : ControllerBase
{
    [HttpGet("businesses/{slug}")]
    public IActionResult GetBusiness(string slug) => NotReady();

    [HttpGet("businesses/{slug}/services")]
    public IActionResult GetServices(string slug) => NotReady();

    [HttpGet("businesses/{slug}/employees")]
    public IActionResult GetEmployees(string slug) => NotReady();

    [HttpGet("businesses/{slug}/availability")]
    public async Task<IActionResult> GetAvailability(
        string slug,
        [FromQuery] Guid serviceId,
        [FromQuery] DateOnly date,
        [FromQuery] Guid? employeeId,
        [FromQuery] int? durationMinutes,
        CancellationToken cancellationToken)
    {
        var result = await availability.GetAsync(slug, serviceId, date, employeeId, durationMinutes, cancellationToken);
        if (!result.Ok)
        {
            return Problem(detail: result.Error, statusCode: result.StatusCode, title: result.StatusCode == StatusCodes.Status404NotFound ? "not_found" : "dependency");
        }

        return new ContentResult
        {
            StatusCode = result.StatusCode,
            Content = result.Body,
            ContentType = result.ContentType,
        };
    }

    [HttpPost("businesses/{slug}/appointments")]
    public IActionResult CreateAppointment(string slug) => NotReady();

    [HttpGet("appointments/{token}")]
    public IActionResult GetAppointment(string token) => NotReady();

    [HttpPost("appointments/{token}/cancel")]
    public IActionResult Cancel(string token) => NotReady();

    [HttpPost("appointments/{token}/reschedule")]
    public IActionResult Reschedule(string token) => NotReady();

    private ObjectResult NotReady() =>
        Problem(
            title: "Not implemented",
            detail: "Public booking is not available yet.",
            statusCode: StatusCodes.Status501NotImplemented);
}
