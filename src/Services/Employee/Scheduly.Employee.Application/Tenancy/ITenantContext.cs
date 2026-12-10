namespace Scheduly.Employee.Application.Tenancy;

public interface ITenantContext
{
    Guid? UserId { get; }

    Guid? BusinessId { get; }

    bool IsOwner { get; }
}
