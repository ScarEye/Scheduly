using Scheduly.BuildingBlocks.Application;
using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.Application;

public sealed record ServiceCommand(
    string Name,
    string? Description,
    DurationMode DurationMode,
    int? DurationMinutes,
    int? MinMinutes,
    int? MaxMinutes,
    int? StepMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    PriceMode PriceMode,
    int? AmountMinor,
    string Currency,
    bool? Active);

public sealed record AssignEmployeeCommand(Guid EmployeeId);

public sealed record ServiceResponse(
    Guid Id,
    Guid BusinessId,
    string Name,
    string? Description,
    string DurationMode,
    int? DurationMinutes,
    int? MinMinutes,
    int? MaxMinutes,
    int? StepMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    string PriceMode,
    int AmountMinor,
    string Currency,
    bool Active,
    IReadOnlyList<Guid> EmployeeIds);

public sealed record EmployeeDirectoryEntry(Guid Id, bool Active);

public interface IServiceRepository
{
    Task AddAsync(ServiceOffering service, CancellationToken cancellationToken);

    Task<ServiceOffering?> FindAsync(Guid serviceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceOffering>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceOffering>> ListAssignedToAsync(Guid employeeId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IEmployeeDirectory
{
    Task<Result<EmployeeDirectoryEntry>> FindAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken);
}

public static class ServiceMapper
{
    public static ServiceResponse ToResponse(ServiceOffering service) => new(
        service.Id,
        service.BusinessId,
        service.Name,
        service.Description,
        service.DurationMode.ToString(),
        service.DurationMinutes,
        service.MinMinutes,
        service.MaxMinutes,
        service.StepMinutes,
        service.BufferBeforeMinutes,
        service.BufferAfterMinutes,
        service.PriceMode.ToString(),
        service.AmountMinor,
        service.Currency,
        service.IsActive,
        service.Assignments.Select(assignment => assignment.EmployeeId).ToArray());
}
