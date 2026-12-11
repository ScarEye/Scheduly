using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Catalog.Application.Tenancy;
using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.Application;

public sealed class ServiceCommandValidator : AbstractValidator<ServiceCommand>
{
    public ServiceCommandValidator()
    {
        RuleFor(command => command.Name).NotEmpty().MaximumLength(120);
        RuleFor(command => command.Currency).NotEmpty().Length(3);
        RuleFor(command => command.Description).MaximumLength(2000);
    }
}

public sealed class CreateService(IValidator<ServiceCommand> validator, IServiceRepository services, ICatalogChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(ServiceCommand command, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner || tenant.BusinessId is not Guid businessId)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Forbidden, "Only the owner can create a service.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (!ServiceOffering.TryCreate(
                businessId,
                command.Name,
                command.Description,
                command.DurationMode,
                command.DurationMinutes,
                command.MinMinutes,
                command.MaxMinutes,
                command.StepMinutes,
                command.BufferBeforeMinutes,
                command.BufferAfterMinutes,
                command.PriceMode,
                command.AmountMinor,
                command.Currency,
                command.Active ?? true,
                out var service,
                out var error)
            || service is null)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, error);
        }

        changes.ServiceChanged(service, time.GetUtcNow());
        await services.AddAsync(service, cancellationToken);
        await services.SaveChangesAsync(cancellationToken);
        return Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }
}

public sealed class UpdateService(IValidator<ServiceCommand> validator, IServiceRepository services, ICatalogChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(Guid serviceId, ServiceCommand command, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Forbidden, "Only the owner can update a service.");
        }

        var service = await FindOwnedAsync(services, tenant, serviceId, cancellationToken);
        if (service is null)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (!service.TryUpdate(
                command.Name,
                command.Description,
                command.DurationMode,
                command.DurationMinutes,
                command.MinMinutes,
                command.MaxMinutes,
                command.StepMinutes,
                command.BufferBeforeMinutes,
                command.BufferAfterMinutes,
                command.PriceMode,
                command.AmountMinor,
                command.Currency,
                command.Active ?? true,
                out var error))
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, error);
        }

        changes.ServiceChanged(service, time.GetUtcNow());
        await services.SaveChangesAsync(cancellationToken);
        return Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }

    internal static async Task<ServiceOffering?> FindOwnedAsync(IServiceRepository services, ITenantContext tenant, Guid serviceId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return null;
        }

        var service = await services.FindAsync(serviceId, cancellationToken);
        return service is not null && service.BusinessId == tenant.BusinessId ? service : null;
    }
}

public sealed class ListServices(IServiceRepository services, ITenantContext tenant)
{
    public async Task<Result<IReadOnlyList<ServiceResponse>>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return Result<IReadOnlyList<ServiceResponse>>.Fail(FailureCodes.Forbidden, "A business membership is required.");
        }

        var rows = await services.ListAsync(cancellationToken);
        return Result<IReadOnlyList<ServiceResponse>>.Success(rows.Select(ServiceMapper.ToResponse).ToArray());
    }
}

public sealed class GetService(IServiceRepository services, ITenantContext tenant)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        var service = await UpdateService.FindOwnedAsync(services, tenant, serviceId, cancellationToken);
        return service is null
            ? Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.")
            : Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }
}

public sealed class AssignEmployee(IServiceRepository services, ICatalogChangeLog changes, IEmployeeDirectory employees, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(Guid serviceId, Guid employeeId, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner || tenant.BusinessId is not Guid businessId)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Forbidden, "Only the owner can assign an employee.");
        }

        var service = await UpdateService.FindOwnedAsync(services, tenant, serviceId, cancellationToken);
        if (service is null)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.");
        }

        var employee = await employees.FindAsync(businessId, employeeId, cancellationToken);
        if (!employee.IsSuccess || employee.Value is null)
        {
            var code = employee.Failure?.Code == FailureCodes.Dependency ? FailureCodes.Dependency : FailureCodes.NotFound;
            var detail = employee.Failure?.Code == FailureCodes.Dependency
                ? employee.Failure.Detail
                : "That employee is not part of this business.";
            return Result<ServiceResponse>.Fail(code, detail);
        }

        if (!employee.Value.Active)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, "A deactivated employee cannot be assigned.");
        }

        if (!service.TryAssign(employeeId, out var error))
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Validation, error);
        }

        changes.AssignmentsChanged(service, time.GetUtcNow());
        await services.SaveChangesAsync(cancellationToken);
        return Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }
}

public sealed class UnassignEmployee(IServiceRepository services, ICatalogChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(Guid serviceId, Guid employeeId, CancellationToken cancellationToken)
    {
        if (!tenant.IsOwner)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.Forbidden, "Only the owner can unassign an employee.");
        }

        var service = await UpdateService.FindOwnedAsync(services, tenant, serviceId, cancellationToken);
        if (service is null)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.");
        }

        service.Unassign(employeeId);
        changes.AssignmentsChanged(service, time.GetUtcNow());
        await services.SaveChangesAsync(cancellationToken);
        return Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }
}

public sealed class RemoveEmployeeAssignments(IServiceRepository services, ICatalogChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId != businessId)
        {
            return Result.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        var assigned = await services.ListAssignedToAsync(employeeId, cancellationToken);
        foreach (var service in assigned)
        {
            if (service.BusinessId == businessId)
            {
                service.Unassign(employeeId);
                changes.AssignmentsChanged(service, time.GetUtcNow());
            }
        }

        await services.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class GetServiceInternal(IServiceRepository services, ITenantContext tenant)
{
    public async Task<Result<ServiceResponse>> ExecuteAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId != businessId)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.");
        }

        var service = await services.FindAsync(serviceId, cancellationToken);
        if (service is null || service.BusinessId != businessId)
        {
            return Result<ServiceResponse>.Fail(FailureCodes.NotFound, "Service was not found.");
        }

        return Result<ServiceResponse>.Success(ServiceMapper.ToResponse(service));
    }
}
