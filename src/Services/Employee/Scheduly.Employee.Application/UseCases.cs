using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Employee.Application.Tenancy;
using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Application;

public sealed class InviteEmployeeValidator : AbstractValidator<InviteEmployeeCommand>
{
    public InviteEmployeeValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(command => command.Name).NotEmpty().MaximumLength(120);
    }
}

public sealed class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeValidator()
    {
        RuleFor(command => command.Name).NotEmpty().MaximumLength(120);
    }
}

public sealed class InviteEmployee(
    IValidator<InviteEmployeeCommand> validator,
    IEmployeeRepository employees,
    IIdentityInvitations identity,
    ITenantContext tenant,
    TimeProvider time)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(InviteEmployeeCommand command, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner || tenant.BusinessId is not Guid businessId)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Forbidden, "Only the owner can invite employees.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        var email = command.Email.Trim().ToLowerInvariant();
        if (await employees.FindByEmailAsync(email, cancellationToken) is not null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Conflict, "An employee with that email already exists.");
        }

        if (!EmployeeProfile.TryInvite(businessId, command.Name, email, command.BookOnBehalf, command.ManageOwnSchedule, time.GetUtcNow(), out var employee, out var error) || employee is null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Validation, error);
        }

        await employees.AddAsync(employee, cancellationToken);
        await employees.SaveChangesAsync(cancellationToken);

        var invited = await identity.InviteAsync(email, employee.Name, businessId, cancellationToken);
        if (!invited.IsSuccess || invited.Value == Guid.Empty)
        {
            employees.Remove(employee);
            await employees.SaveChangesAsync(cancellationToken);
            return Result<EmployeeResponse>.Fail(invited.Failure?.Code ?? FailureCodes.Dependency, invited.Failure?.Detail ?? "Identity did not send the invitation.");
        }

        employee.AttachIdentity(invited.Value);
        await employees.SaveChangesAsync(cancellationToken);
        return Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }
}

public sealed class ListEmployees(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<IReadOnlyList<EmployeeResponse>>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return Result<IReadOnlyList<EmployeeResponse>>.Fail(FailureCodes.Forbidden, "A business membership is required.");
        }

        var rows = await employees.ListAsync(cancellationToken);
        return Result<IReadOnlyList<EmployeeResponse>>.Success(rows.Select(EmployeeMapper.ToResponse).ToArray());
    }
}

public sealed class GetEmployee(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var employee = await FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        return employee is null
            ? Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Employee was not found.")
            : Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }

    internal static async Task<EmployeeProfile?> FindInTenantAsync(IEmployeeRepository employees, ITenantContext tenant, Guid employeeId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return null;
        }

        var employee = await employees.FindAsync(employeeId, cancellationToken);
        return employee is not null && employee.BusinessId == tenant.BusinessId ? employee : null;
    }
}

public sealed class UpdateEmployee(IValidator<UpdateEmployeeCommand> validator, IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(Guid employeeId, UpdateEmployeeCommand command, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Forbidden, "Only the owner can change an employee profile.");
        }

        var employee = await GetEmployee.FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        if (employee is null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        employee.ChangePermissions(command.Name, command.BookOnBehalf, command.ManageOwnSchedule);
        await employees.SaveChangesAsync(cancellationToken);
        return Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }
}

public sealed class ReplaceSchedule(IEmployeeRepository employees, IEmployeeChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(Guid employeeId, ReplaceScheduleCommand command, CancellationToken cancellationToken)
    {
        var employee = await GetEmployee.FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        if (employee is null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        if (!CanEditSchedule(employee, tenant))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Forbidden, "You cannot edit this schedule.");
        }

        var hours = command.Hours ?? [];
        var breaks = command.Breaks ?? [];
        var holidays = command.Holidays ?? [];
        if (!employee.TryReplaceSchedule(
                hours.Select(item => (item.Day, item.StartsAt, item.EndsAt)).ToArray(),
                breaks.Select(item => (item.Day, item.StartsAt, item.EndsAt)).ToArray(),
                holidays.Select(item => (item.Date, item.Name)).ToArray(),
                out var error))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Validation, error);
        }

        changes.ScheduleChanged(employee, time.GetUtcNow());
        await employees.SaveChangesAsync(cancellationToken);
        return Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }

    internal static bool CanEditSchedule(EmployeeProfile employee, ITenantContext tenant)
    {
        if (tenant.IsOwner && tenant.BusinessId == employee.BusinessId)
        {
            return true;
        }

        return employee.IsActive
            && employee.ManageOwnSchedule
            && employee.IdentityUserId is Guid identityUserId
            && identityUserId == tenant.UserId;
    }
}

public sealed class AddTimeOff(IEmployeeRepository employees, IEmployeeChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(Guid employeeId, AddTimeOffCommand command, CancellationToken cancellationToken)
    {
        var employee = await GetEmployee.FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        if (employee is null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        if (!ReplaceSchedule.CanEditSchedule(employee, tenant))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Forbidden, "You cannot edit this schedule.");
        }

        if (!employee.TryAddTimeOff(command.StartsAt, command.EndsAt, command.Note, out _, out var error))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Validation, error);
        }

        changes.TimeOffChanged(employee, time.GetUtcNow());
        await employees.SaveChangesAsync(cancellationToken);
        return Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }
}

public sealed class RemoveTimeOff(IEmployeeRepository employees, IEmployeeChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<EmployeeResponse>> ExecuteAsync(Guid employeeId, Guid timeOffId, CancellationToken cancellationToken)
    {
        var employee = await GetEmployee.FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        if (employee is null)
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        if (!ReplaceSchedule.CanEditSchedule(employee, tenant))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.Forbidden, "You cannot edit this schedule.");
        }

        if (!employee.RemoveTimeOff(timeOffId))
        {
            return Result<EmployeeResponse>.Fail(FailureCodes.NotFound, "Time off was not found.");
        }

        changes.TimeOffChanged(employee, time.GetUtcNow());
        await employees.SaveChangesAsync(cancellationToken);
        return Result<EmployeeResponse>.Success(EmployeeMapper.ToResponse(employee));
    }
}

public sealed class DeactivateEmployee(IEmployeeRepository employees, IEmployeeChangeLog changes, ICatalogAssignments catalog, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner || tenant.BusinessId is not Guid businessId)
        {
            return Result.Fail(FailureCodes.Forbidden, "Only the owner can deactivate an employee.");
        }

        var employee = await GetEmployee.FindInTenantAsync(employees, tenant, employeeId, cancellationToken);
        if (employee is null)
        {
            return Result.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        var removed = await catalog.RemoveEmployeeAsync(businessId, employee.Id, cancellationToken);
        if (!removed.IsSuccess)
        {
            return removed;
        }

        employee.Deactivate();
        changes.Deactivated(employee, time.GetUtcNow());
        await employees.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class ActivateInvitedEmployee(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result> ExecuteAsync(Guid identityUserId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null || identityUserId == Guid.Empty)
        {
            return Result.Fail(FailureCodes.Validation, "Business and user are required.");
        }

        var employee = await employees.FindByIdentityAsync(identityUserId, cancellationToken);
        if (employee is null || employee.BusinessId != tenant.BusinessId)
        {
            return Result.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        if (!employee.TryActivate(out var error))
        {
            return Result.Fail(FailureCodes.Conflict, error);
        }

        await employees.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class ListEmployeesInternal(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<IReadOnlyList<EmployeeSummaryResponse>>> ExecuteAsync(Guid businessId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId != businessId)
        {
            return Result<IReadOnlyList<EmployeeSummaryResponse>>.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        var rows = await employees.ListAsync(cancellationToken);
        return Result<IReadOnlyList<EmployeeSummaryResponse>>.Success(
            rows.Select(employee => new EmployeeSummaryResponse(employee.Id, employee.Name, employee.IsActive, employee.IdentityUserId)).ToArray());
    }
}

public sealed class GetEmployeeInternal(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<EmployeeSummaryResponse>> ExecuteAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId != businessId)
        {
            return Result<EmployeeSummaryResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        var employee = await employees.FindAsync(employeeId, cancellationToken);
        if (employee is null || employee.BusinessId != businessId)
        {
            return Result<EmployeeSummaryResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        return Result<EmployeeSummaryResponse>.Success(new EmployeeSummaryResponse(employee.Id, employee.Name, employee.IsActive, employee.IdentityUserId));
    }
}

public sealed class GetCalendar(IEmployeeRepository employees, ITenantContext tenant)
{
    public async Task<Result<CalendarResponse>> ExecuteAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (to <= from)
        {
            return Result<CalendarResponse>.Fail(FailureCodes.Validation, "The calendar range must end after it starts.");
        }

        if (tenant.BusinessId != businessId)
        {
            return Result<CalendarResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        var employee = await employees.FindAsync(employeeId, cancellationToken);
        if (employee is null || employee.BusinessId != businessId)
        {
            return Result<CalendarResponse>.Fail(FailureCodes.NotFound, "Employee was not found.");
        }

        return Result<CalendarResponse>.Success(EmployeeMapper.ToCalendar(employee, from, to));
    }
}
