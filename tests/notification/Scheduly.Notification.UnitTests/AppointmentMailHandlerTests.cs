using Microsoft.Extensions.Logging;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Scheduly.Notification.Application;
using Scheduly.Notification.Infrastructure.Messaging;

namespace Scheduly.Notification.UnitTests;

public sealed class AppointmentMailHandlerTests
{
    private const string Token = "management-token-value";
    private const string GuestEmail = "ada@example.com";
    private const string BusinessEmail = "desk@salon.example";

    [Fact]
    public async Task Booked_event_sends_one_guest_and_one_business_delivery()
    {
        var fixture = Fixture();
        var envelope = Booked(fixture.AppointmentId, fixture.BusinessId);
        await fixture.Handler.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(2, fixture.Sender.Sent.Count);
        var guest = fixture.Sender.Sent.Single(mail => mail.To == GuestEmail);
        var business = fixture.Sender.Sent.Single(mail => mail.To == BusinessEmail);
        Assert.Contains(Token, guest.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, business.Text, StringComparison.Ordinal);
        Assert.Contains(MailTemplates.GuestReminder, fixture.Log.Rows.Select(row => row.TemplateKey));
        var lines = string.Join('\n', fixture.Logger.Lines);
        Assert.DoesNotContain(Token, lines, StringComparison.Ordinal);
        Assert.DoesNotContain(GuestEmail, lines, StringComparison.Ordinal);
        Assert.DoesNotContain(BusinessEmail, lines, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_event_id_does_not_send_a_second_guest_email()
    {
        var fixture = Fixture();
        var envelope = Booked(fixture.AppointmentId, fixture.BusinessId);
        await fixture.Handler.HandleAsync(envelope, CancellationToken.None);
        await fixture.Handler.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(1, fixture.Sender.Sent.Count(mail => mail.To == GuestEmail));
    }

    [Fact]
    public async Task Smtp_failure_retries_then_marks_the_delivery_failed()
    {
        var fixture = Fixture();
        fixture.Sender.Fail = true;
        var envelope = Booked(fixture.AppointmentId, fixture.BusinessId);
        IntegrationAttempt.Set(0);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Handler.HandleAsync(envelope, CancellationToken.None));
        var pending = fixture.Log.Rows.Single(row => row.TemplateKey == MailTemplates.GuestConfirmation);
        Assert.Equal(DeliveryStates.Pending, pending.Status);
        Assert.Equal(1, pending.Attempts);
        Assert.NotNull(pending.SensitiveBody);

        IntegrationAttempt.Set(2);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Handler.HandleAsync(envelope, CancellationToken.None));
        var failed = fixture.Log.Rows.Single(row => row.TemplateKey == MailTemplates.GuestConfirmation);
        Assert.Equal(DeliveryStates.Failed, failed.Status);
        Assert.Null(failed.SensitiveBody);
        Assert.DoesNotContain(Token, string.Join('\n', fixture.Logger.Lines), StringComparison.Ordinal);
        Assert.DoesNotContain(GuestEmail, string.Join('\n', fixture.Logger.Lines), StringComparison.Ordinal);
        IntegrationAttempt.Set(0);
    }

    [Fact]
    public async Task Reminder_is_not_sent_after_cancel()
    {
        var fixture = Fixture();
        await fixture.Handler.HandleAsync(Booked(fixture.AppointmentId, fixture.BusinessId), CancellationToken.None);
        Assert.Equal(DeliveryStates.Pending, fixture.Log.Rows.Single(row => row.TemplateKey == MailTemplates.GuestReminder).Status);

        await fixture.Handler.HandleAsync(Cancelled(fixture.AppointmentId, fixture.BusinessId), CancellationToken.None);
        Assert.Equal(DeliveryStates.Cancelled, fixture.Log.Rows.Single(row => row.TemplateKey == MailTemplates.GuestReminder).Status);

        fixture.Clock.Now = new DateTimeOffset(2026, 6, 14, 12, 0, 0, TimeSpan.Zero);
        fixture.Sender.Sent.Clear();
        await fixture.Notifier.DispatchDueRemindersAsync(CancellationToken.None);
        Assert.DoesNotContain(fixture.Sender.Sent, mail => mail.Subject.Contains("Reminder", StringComparison.Ordinal));
    }

    private static FixtureBag Fixture()
    {
        var clock = new Clock { Now = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero) };
        var log = new MemoryLog();
        var sender = new FakeSender();
        var logger = new CaptureLogger();
        var notifier = new AppointmentNotifier(
            log,
            sender,
            logger,
            clock,
            new NotificationMailSettings("http://localhost:8080/api/public/appointments", DeliveryRetry.Budget));
        return new FixtureBag(notifier, new AppointmentMailHandler(notifier), log, sender, logger, clock, Guid.NewGuid(), Guid.NewGuid());
    }

    private static IntegrationEventEnvelope Booked(Guid appointmentId, Guid businessId) =>
        Envelope(new AppointmentBooked(
            Guid.NewGuid(),
            businessId,
            appointmentId,
            Guid.NewGuid(),
            new DateTimeOffset(2026, 6, 15, 8, 45, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 15, 9, 45, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero),
            Notice(token: Token)));

    private static IntegrationEventEnvelope Cancelled(Guid appointmentId, Guid businessId) =>
        Envelope(new AppointmentCancelled(
            Guid.NewGuid(),
            businessId,
            appointmentId,
            Guid.NewGuid(),
            new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero),
            Notice(token: null)));

    private static IntegrationEventEnvelope Envelope<T>(T body)
    {
        var eventId = body switch
        {
            AppointmentBooked booked => booked.EventId,
            AppointmentCancelled cancelled => cancelled.EventId,
            _ => throw new InvalidOperationException("Unsupported test event."),
        };
        var occurred = body switch
        {
            AppointmentBooked booked => booked.OccurredAt,
            AppointmentCancelled cancelled => cancelled.OccurredAt,
            _ => throw new InvalidOperationException("Unsupported test event."),
        };
        var type = typeof(T).Name;
        var payload = EventJson.Serialize(body);
        return EventJson.Read(EventJson.EnvelopeBytes(eventId, type, EventVersions.Current, occurred, null, payload));
    }

    private static AppointmentNotice Notice(string? token) => new(
        "Ada",
        GuestEmail,
        "North Salon",
        BusinessEmail,
        "Haircut",
        "Sam",
        new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 6, 15, 9, 30, 0, TimeSpan.Zero),
        "UTC",
        1440,
        token);

    private sealed record FixtureBag(
        AppointmentNotifier Notifier,
        AppointmentMailHandler Handler,
        MemoryLog Log,
        FakeSender Sender,
        CaptureLogger Logger,
        Clock Clock,
        Guid AppointmentId,
        Guid BusinessId);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeSender : IAppointmentMailSender
    {
        public List<RenderedMail> Sent { get; } = [];

        public bool Fail { get; set; }

        public Task SendAsync(RenderedMail mail, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("SMTP send failed.");
            }

            Sent.Add(mail);
            return Task.CompletedTask;
        }
    }

    private sealed class CaptureLogger : ILogger<AppointmentNotifier>
    {
        public List<string> Lines { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Add(formatter(state, exception));
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class MemoryLog : INotificationLog
    {
        public List<StoredDelivery> Rows { get; } = [];

        private readonly HashSet<Guid> _inbox = [];

        public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
            Task.FromResult(_inbox.Contains(eventId));

        public Task MarkProcessedAsync(Guid eventId, string type, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            _inbox.Add(eventId);
            return Task.CompletedTask;
        }

        public Task<StoredDelivery?> FindAsync(Guid eventId, string templateKey, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.SingleOrDefault(row => row.EventId == eventId && row.TemplateKey == templateKey));

        public Task<StoredDelivery?> FindOpenReminderAsync(Guid appointmentId, int leadMinutes, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.SingleOrDefault(row =>
                row.AppointmentId == appointmentId
                && row.LeadMinutes == leadMinutes
                && row.TemplateKey == MailTemplates.GuestReminder
                && row.Status == DeliveryStates.Pending));

        public Task<IReadOnlyList<StoredDelivery>> OpenRemindersAsync(Guid appointmentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredDelivery>>(Rows.Where(row =>
                row.AppointmentId == appointmentId
                && row.TemplateKey == MailTemplates.GuestReminder
                && row.Status == DeliveryStates.Pending).ToArray());

        public Task<IReadOnlyList<StoredDelivery>> DueRemindersAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredDelivery>>(Rows.Where(row =>
                row.TemplateKey == MailTemplates.GuestReminder
                && row.Status == DeliveryStates.Pending
                && row.DueAt <= now).ToArray());

        public Task<IReadOnlyList<StoredDelivery>> ListAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredDelivery>>(Rows.Where(row => row.BusinessId == businessId && row.AppointmentId == appointmentId).ToArray());

        public Task SaveAsync(StoredDelivery delivery, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == delivery.Id);
            if (index < 0)
            {
                Rows.Add(delivery);
            }
            else
            {
                Rows[index] = delivery;
            }

            return Task.CompletedTask;
        }
    }
}
