using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.Application;

public interface ICatalogChangeLog
{
    void ServiceChanged(ServiceOffering service, DateTimeOffset occurredAt);

    void AssignmentsChanged(ServiceOffering service, DateTimeOffset occurredAt);
}
