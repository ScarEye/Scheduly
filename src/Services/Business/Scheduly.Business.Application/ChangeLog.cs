using Scheduly.Business.Domain;

namespace Scheduly.Business.Application;

public interface IBusinessChangeLog
{
    void Opened(BusinessProfile profile, DateTimeOffset occurredAt);

    void HoursChanged(BusinessProfile profile, DateTimeOffset occurredAt);

    void PolicyChanged(BusinessProfile profile, DateTimeOffset occurredAt);

    void StatusChanged(BusinessProfile profile, DateTimeOffset occurredAt);

    void DiscardUnpublished();
}
