using System.Globalization;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Business.Application;
using Scheduly.Business.Domain;
using Scheduly.Contracts.V1;

namespace Scheduly.Business.Infrastructure.Persistence;

public sealed class BusinessChangeLog(SchedulyBusinessDbContext db) : IBusinessChangeLog
{
    private readonly List<Guid> _pending = [];

    public void Opened(BusinessProfile profile, DateTimeOffset occurredAt)
    {
        HoursChanged(profile, occurredAt);
        PolicyChanged(profile, occurredAt);
    }

    public void HoursChanged(BusinessProfile profile, DateTimeOffset occurredAt)
    {
        _pending.Add(OutboxWriter.Add(db, new OpeningHoursChanged(
            Guid.Empty,
            profile.Id,
            profile.TimeZoneId,
            profile.AcceptsBookings,
            profile.Hours
                .OrderBy(hours => hours.Day)
                .Select(hours => new LocalIntervalDto(hours.Day.ToString(), Clock(hours.OpensAt), Clock(hours.ClosesAt)))
                .ToArray(),
            occurredAt), occurredAt));
    }

    public void PolicyChanged(BusinessProfile profile, DateTimeOffset occurredAt)
    {
        _pending.Add(OutboxWriter.Add(db, new BookingPolicyChanged(
            Guid.Empty,
            profile.Id,
            profile.TimeZoneId,
            profile.AcceptsBookings,
            profile.Policy.MinimumNoticeMinutes,
            profile.Policy.MaximumAdvanceDays,
            profile.Policy.SlotGridMinutes,
            occurredAt,
            profile.Policy.ReminderLeadMinutes), occurredAt));
    }

    public void StatusChanged(BusinessProfile profile, DateTimeOffset occurredAt)
    {
        if (profile.AcceptsBookings)
        {
            _pending.Add(OutboxWriter.Add(db, new BusinessReactivated(Guid.Empty, profile.Id, occurredAt), occurredAt));
            return;
        }

        _pending.Add(OutboxWriter.Add(db, new BusinessSuspended(Guid.Empty, profile.Id, occurredAt), occurredAt));
    }

    public void DiscardUnpublished()
    {
        OutboxWriter.RemoveUnpublished(db, _pending);
        _pending.Clear();
    }

    private static string Clock(TimeOnly time) => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
