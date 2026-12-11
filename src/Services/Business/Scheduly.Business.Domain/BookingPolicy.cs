namespace Scheduly.Business.Domain;

public sealed class BookingPolicy
{
    public const int DefaultMinimumNoticeMinutes = 60;
    public const int DefaultMaximumAdvanceDays = 60;
    public const int DefaultSlotGridMinutes = 15;
    public const int DefaultCancelCutoffHours = 24;
    public const int DefaultRescheduleCutoffHours = 24;
    public const int DefaultReminderLeadMinutes = 24 * 60;

    private BookingPolicy()
    {
    }

    public int MinimumNoticeMinutes { get; private set; }

    public int MaximumAdvanceDays { get; private set; }

    public int SlotGridMinutes { get; private set; }

    public int CancelCutoffHours { get; private set; }

    public int RescheduleCutoffHours { get; private set; }

    public int ReminderLeadMinutes { get; private set; }

    public static BookingPolicy Defaults() => Create(
        DefaultMinimumNoticeMinutes,
        DefaultMaximumAdvanceDays,
        DefaultSlotGridMinutes,
        DefaultCancelCutoffHours,
        DefaultRescheduleCutoffHours,
        DefaultReminderLeadMinutes);

    public static BookingPolicy Create(
        int minimumNoticeMinutes,
        int maximumAdvanceDays,
        int slotGridMinutes,
        int cancelCutoffHours,
        int rescheduleCutoffHours,
        int reminderLeadMinutes = DefaultReminderLeadMinutes)
    {
        if (minimumNoticeMinutes <= 0 || maximumAdvanceDays <= 0 || slotGridMinutes <= 0)
        {
            throw new ArgumentException("Notice, advance window, and slot grid must be positive.");
        }

        if (cancelCutoffHours < 0 || rescheduleCutoffHours < 0)
        {
            throw new ArgumentException("Cancellation and reschedule cutoffs cannot be negative.");
        }

        var lead = reminderLeadMinutes > 0 ? reminderLeadMinutes : DefaultReminderLeadMinutes;
        return new BookingPolicy
        {
            MinimumNoticeMinutes = minimumNoticeMinutes,
            MaximumAdvanceDays = maximumAdvanceDays,
            SlotGridMinutes = slotGridMinutes,
            CancelCutoffHours = cancelCutoffHours,
            RescheduleCutoffHours = rescheduleCutoffHours,
            ReminderLeadMinutes = lead,
        };
    }
}
