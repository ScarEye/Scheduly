using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Business.Application;
using Scheduly.Business.Domain;

namespace Scheduly.Business.Api;

[ApiController]
[Authorize]
[Route("api/businesses")]
public sealed class BusinessController(
    CreateBusiness createBusiness,
    UpdateBusiness updateBusiness,
    ReplaceHours replaceHours,
    ReplacePolicy replacePolicy,
    GetCurrentBusiness getCurrent,
    CheckSlug checkSlug) : ControllerBase
{
    [HttpGet("slug-availability")]
    public async Task<IActionResult> SlugAvailability([FromQuery] string? slug, CancellationToken cancellationToken)
    {
        var result = await checkSlug.ExecuteAsync(slug, cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] BusinessRequest request, CancellationToken cancellationToken)
    {
        var result = await createBusiness.ExecuteAsync(request.ToCommand(), cancellationToken);
        return ApiResults.From(this, result, business => Created("/api/businesses/current", business));
    }

    [HttpGet("current")]
    public async Task<IActionResult> Current(CancellationToken cancellationToken)
    {
        var result = await getCurrent.ExecuteAsync(cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("current")]
    public async Task<IActionResult> Update([FromBody] BusinessRequest request, CancellationToken cancellationToken)
    {
        var result = await updateBusiness.ExecuteAsync(request.ToCommand(), cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("current/hours")]
    public async Task<IActionResult> Hours([FromBody] HoursRequest request, CancellationToken cancellationToken)
    {
        var result = await replaceHours.ExecuteAsync(request.Hours, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("current/policies")]
    public async Task<IActionResult> Policies([FromBody] PolicyCommand request, CancellationToken cancellationToken)
    {
        var result = await replacePolicy.ExecuteAsync(request, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    public sealed record BusinessRequest(
        string Name,
        string Slug,
        string? Description,
        string? ContactEmail,
        string? ContactPhone,
        string? LogoUrl,
        string? CoverUrl,
        string TimeZoneId,
        string AddressLine1,
        string? AddressLine2,
        string City,
        string? Region,
        string? PostalCode,
        string Country,
        Guid? BusinessId,
        IReadOnlyList<HoursInput>? Hours)
    {
        public BusinessCommand ToCommand() => new(
            Name,
            Slug,
            Description,
            ContactEmail,
            ContactPhone,
            LogoUrl,
            CoverUrl,
            TimeZoneId,
            AddressLine1,
            AddressLine2,
            City,
            Region,
            PostalCode,
            Country,
            Hours ?? []);
    }

    public sealed record HoursRequest(IReadOnlyList<HoursInput> Hours);
}

[ApiController]
[Authorize(Roles = AccountRoles.PlatformAdmin)]
[Route("api/admin/businesses")]
public sealed class AdminBusinessController(ListBusinesses listBusinesses, ChangeBusinessStatus changeStatus) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var businesses = await listBusinesses.ExecuteAsync(cancellationToken);
        return Ok(businesses);
    }

    [HttpPost("{id:guid}/suspend")]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        var result = await changeStatus.ExecuteAsync(id, active: false, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    [HttpPost("{id:guid}/activate")]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        var result = await changeStatus.ExecuteAsync(id, active: true, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }
}

[ApiController]
[Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "BusinessProfileRead")]
[Route("internal/businesses")]
public sealed class InternalBusinessController(GetBusinessBySlug getBusinessBySlug, GetBookingContext getBookingContext) : ControllerBase
{
    [HttpGet("by-slug/{slug}")]
    public async Task<IActionResult> BySlug(string slug, CancellationToken cancellationToken)
    {
        var result = await getBusinessBySlug.ExecuteAsync(slug, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpGet("{businessId:guid}/booking-context")]
    public async Task<IActionResult> BookingContext(Guid businessId, CancellationToken cancellationToken)
    {
        var result = await getBookingContext.ExecuteAsync(businessId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }
}

file static class AccountRoles
{
    public const string PlatformAdmin = "PlatformAdmin";
}
