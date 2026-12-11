using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Catalog.Application;

namespace Scheduly.Catalog.Api;

[ApiController]
[Authorize]
[Route("api/services")]
public sealed class CatalogController(
    CreateService createService,
    UpdateService updateService,
    ListServices listServices,
    GetService getService,
    AssignEmployee assignEmployee,
    UnassignEmployee unassignEmployee) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ServiceCommand command, CancellationToken cancellationToken)
    {
        var result = await createService.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, service => Created($"/api/services/{service.Id}", service));
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await listServices.ExecuteAsync(cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await getService.ExecuteAsync(id, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] ServiceCommand command, CancellationToken cancellationToken)
    {
        var result = await updateService.ExecuteAsync(id, command, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/assignments")]
    public async Task<IActionResult> Assign(Guid id, [FromBody] AssignEmployeeCommand command, CancellationToken cancellationToken)
    {
        var result = await assignEmployee.ExecuteAsync(id, command.EmployeeId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpDelete("{id:guid}/assignments/{employeeId:guid}")]
    public async Task<IActionResult> Unassign(Guid id, Guid employeeId, CancellationToken cancellationToken)
    {
        var result = await unassignEmployee.ExecuteAsync(id, employeeId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }
}

[ApiController]
[Route("internal/businesses/{businessId:guid}")]
public sealed class InternalCatalogController(
    HttpTenantContext tenant,
    ListServices listServices,
    GetServiceInternal getServiceInternal,
    RemoveEmployeeAssignments removeEmployeeAssignments) : ControllerBase
{
    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "CatalogServiceRead")]
    [HttpGet("services")]
    public async Task<IActionResult> List(Guid businessId, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await listServices.ExecuteAsync(cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "CatalogServiceRead")]
    [HttpGet("services/{serviceId:guid}")]
    public async Task<IActionResult> Get(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await getServiceInternal.ExecuteAsync(businessId, serviceId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "CatalogAssignmentRevoke")]
    [HttpPost("employees/{employeeId:guid}/assignments/remove")]
    public async Task<IActionResult> RemoveAssignments(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await removeEmployeeAssignments.ExecuteAsync(businessId, employeeId, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }
}
