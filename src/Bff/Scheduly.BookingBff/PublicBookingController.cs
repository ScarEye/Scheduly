using Microsoft.AspNetCore.Mvc;

namespace Scheduly.BookingBff;

[ApiController]
[Route("api/public")]
public sealed class PublicBookingController : ControllerBase
{
    [HttpGet("businesses/{slug}")]
    public IActionResult GetBusiness(string slug) => NotReady();

    [HttpGet("businesses/{slug}/services")]
    public IActionResult GetServices(string slug) => NotReady();

    [HttpGet("businesses/{slug}/employees")]
    public IActionResult GetEmployees(string slug) => NotReady();

    [HttpGet("businesses/{slug}/availability")]
    public IActionResult GetAvailability(string slug) => NotReady();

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
