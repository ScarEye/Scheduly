namespace Scheduly.Business.Application.Tenancy;

public interface ITenantContext
{
    Guid? UserId { get; }

    Guid? BusinessId { get; }

    bool IsPlatformAdmin { get; }
}
