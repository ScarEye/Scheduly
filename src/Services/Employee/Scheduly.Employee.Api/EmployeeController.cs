using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Employee.Application;

namespace Scheduly.Employee.Api;

[ApiController]
[Authorize]
[Route("api/employees")]
public sealed class EmployeeController(
    InviteEmployee inviteEmployee,
    ListEmployees listEmployees,
    GetEmployee getEmployee,
    UpdateEmployee updateEmployee,
    ReplaceSchedule replaceSchedule,
    AddTimeOff addTimeOff,
    RemoveTimeOff removeTimeOff,
    DeactivateEmployee deactivateEmployee) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Invite([FromBody] InviteEmployeeCommand command, CancellationToken cancellationToken)
    {
        var result = await inviteEmployee.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, employee => Created($"/api/employees/{employee.Id}", employee));
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await listEmployees.ExecuteAsync(cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await getEmployee.ExecuteAsync(id, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeCommand command, CancellationToken cancellationToken)
    {
        var result = await updateEmployee.ExecuteAsync(id, command, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPut("{id:guid}/schedule")]
    public async Task<IActionResult> Schedule(Guid id, [FromBody] ReplaceScheduleCommand command, CancellationToken cancellationToken)
    {
        var result = await replaceSchedule.ExecuteAsync(id, command, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/time-off")]
    public async Task<IActionResult> AddAbsence(Guid id, [FromBody] AddTimeOffCommand command, CancellationToken cancellationToken)
    {
        var result = await addTimeOff.ExecuteAsync(id, command, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpDelete("{id:guid}/time-off/{timeOffId:guid}")]
    public async Task<IActionResult> RemoveAbsence(Guid id, Guid timeOffId, CancellationToken cancellationToken)
    {
        var result = await removeTimeOff.ExecuteAsync(id, timeOffId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await deactivateEmployee.ExecuteAsync(id, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }
}

[ApiController]
[Route("internal/businesses/{businessId:guid}")]
public sealed class InternalEmployeeController(
    HttpTenantContext tenant,
    ActivateInvitedEmployee activateInvitedEmployee,
    ListEmployeesInternal listEmployeesInternal,
    GetEmployeeInternal getEmployeeInternal,
    GetCalendar getCalendar) : ControllerBase
{
    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "EmployeeActivation")]
    [HttpPost("activations")]
    public async Task<IActionResult> Activate(Guid businessId, [FromBody] ActivationRequest request, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await activateInvitedEmployee.ExecuteAsync(request.IdentityUserId, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "EmployeeDirectoryRead")]
    [HttpGet("employees")]
    public async Task<IActionResult> List(Guid businessId, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await listEmployeesInternal.ExecuteAsync(businessId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "EmployeeDirectoryRead")]
    [HttpGet("employees/{employeeId:guid}")]
    public async Task<IActionResult> Get(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await getEmployeeInternal.ExecuteAsync(businessId, employeeId, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "EmployeeDirectoryRead")]
    [HttpGet("employees/{employeeId:guid}/calendar")]
    public async Task<IActionResult> Calendar(Guid businessId, Guid employeeId, [FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to, CancellationToken cancellationToken)
    {
        tenant.UseBusiness(businessId);
        var result = await getCalendar.ExecuteAsync(businessId, employeeId, from, to, cancellationToken);
        return ApiResults.From(this, result, Ok);
    }

    public sealed record ActivationRequest(Guid IdentityUserId);
}
