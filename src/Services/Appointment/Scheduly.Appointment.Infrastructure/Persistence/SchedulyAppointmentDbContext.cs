using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NpgsqlTypes;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;

namespace Scheduly.Appointment.Infrastructure.Persistence;

public sealed class AppointmentRecord
{
    public Guid Id { get; set; }

    public Guid BusinessId { get; set; }

    public Guid EmployeeId { get; set; }

    public string EmployeeName { get; set; } = string.Empty;

    public Guid ServiceId { get; set; }

    public string ServiceName { get; set; } = string.Empty;

    public string Status { get; set; } = "confirmed";

    public string CustomerName { get; set; } = string.Empty;

    public string CustomerEmail { get; set; } = string.Empty;

    public string? CustomerPhone { get; set; }

    public DateTimeOffset VisitStart { get; set; }

    public DateTimeOffset VisitEnd { get; set; }

    public DateTimeOffset BlockedStart { get; set; }

    public DateTimeOffset BlockedEnd { get; set; }

    public string DurationMode { get; set; } = string.Empty;

    public int DurationMinutes { get; set; }

    public int? CatalogDurationMinutes { get; set; }

    public int? MinimumMinutes { get; set; }

    public int? MaximumMinutes { get; set; }

    public int? StepMinutes { get; set; }

    public int BufferBeforeMinutes { get; set; }

    public int BufferAfterMinutes { get; set; }

    public string PriceMode { get; set; } = string.Empty;

    public int AmountMinor { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int CancelCutoffHours { get; set; }

    public int RescheduleCutoffHours { get; set; }

    public int MinimumNoticeMinutes { get; set; }

    public int MaximumAdvanceDays { get; set; }

    public int SlotGridMinutes { get; set; }

    public string TimeZoneId { get; set; } = string.Empty;

    public string BusinessName { get; set; } = string.Empty;

    public string? BusinessContactEmail { get; set; }

    public int ReminderLeadMinutes { get; set; } = 1440;

    public string Channel { get; set; } = "guest";

    public Guid? OverrideActorId { get; set; }

    public string? OverrideReason { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AppointmentHistoryRecord
{
    public Guid Id { get; set; }

    public Guid AppointmentId { get; set; }

    public Guid BusinessId { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset VisitStart { get; set; }

    public DateTimeOffset VisitEnd { get; set; }

    public DateTimeOffset? PreviousVisitStart { get; set; }

    public DateTimeOffset? PreviousVisitEnd { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public string Channel { get; set; } = string.Empty;

    public Guid? ActorId { get; set; }

    public string? Reason { get; set; }
}

public sealed class IdempotencyRecord
{
    public Guid Id { get; set; }

    public Guid BusinessId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public string PayloadHash { get; set; } = string.Empty;

    public string ResponseJson { get; set; } = string.Empty;

    public Guid? AppointmentId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SchedulyAppointmentDbContext : DbContext
{
    private readonly IQueryTenant _tenant;

    public SchedulyAppointmentDbContext(DbContextOptions<SchedulyAppointmentDbContext> options)
        : this(options, EmptyTenant.Instance)
    {
    }

    public SchedulyAppointmentDbContext(DbContextOptions<SchedulyAppointmentDbContext> options, IQueryTenant tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId;

    public DbSet<AppointmentRecord> Appointments => Set<AppointmentRecord>();

    public DbSet<AppointmentHistoryRecord> History => Set<AppointmentHistoryRecord>();

    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        OutboxModel.Configure(builder);

        builder.Entity<AppointmentRecord>(entity =>
        {
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.EmployeeName).HasMaxLength(120);
            entity.Property(row => row.ServiceName).HasMaxLength(120);
            entity.Property(row => row.Status).HasMaxLength(16);
            entity.Property(row => row.CustomerName).HasMaxLength(120);
            entity.Property(row => row.CustomerEmail).HasMaxLength(200);
            entity.Property(row => row.CustomerPhone).HasMaxLength(40);
            entity.Property(row => row.DurationMode).HasMaxLength(16);
            entity.Property(row => row.PriceMode).HasMaxLength(16);
            entity.Property(row => row.Currency).HasMaxLength(3);
            entity.Property(row => row.TimeZoneId).HasMaxLength(80);
            entity.Property(row => row.BusinessName).HasMaxLength(120).HasDefaultValue(string.Empty);
            entity.Property(row => row.BusinessContactEmail).HasMaxLength(200);
            entity.Property(row => row.ReminderLeadMinutes).HasDefaultValue(1440);
            entity.Property(row => row.Channel).HasMaxLength(16);
            entity.Property(row => row.OverrideReason).HasMaxLength(500);
            entity.Property(row => row.TokenHash).HasMaxLength(32);
            entity.HasIndex(row => row.TokenHash).IsUnique();
            entity.HasIndex(row => new { row.BusinessId, row.EmployeeId, row.VisitStart });
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
            entity.Property<NpgsqlRange<DateTime>>("BlockedRange")
                .HasColumnType("tstzrange")
                .HasComputedColumnSql("tstzrange(blocked_start, blocked_end, '[)')", stored: true);
        });

        builder.Entity<AppointmentHistoryRecord>(entity =>
        {
            entity.ToTable("appointment_history");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Status).HasMaxLength(16);
            entity.Property(row => row.Channel).HasMaxLength(16);
            entity.Property(row => row.Reason).HasMaxLength(500);
            entity.HasIndex(row => row.AppointmentId);
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        builder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("idempotency_key");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.IdempotencyKey).HasMaxLength(200);
            entity.Property(row => row.PayloadHash).HasMaxLength(64);
            entity.HasIndex(row => new { row.BusinessId, row.IdempotencyKey }).IsUnique();
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        SnakeCase.Apply(builder);
        builder.Entity<AppointmentRecord>().ToTable("appointment");
    }

    private sealed class EmptyTenant : IQueryTenant
    {
        public static readonly EmptyTenant Instance = new();

        public Guid BusinessId => Guid.Empty;

        public void Use(Guid businessId) => _ = businessId;
    }
}

public sealed class SchedulyAppointmentDbContextFactory : IDesignTimeDbContextFactory<SchedulyAppointmentDbContext>
{
    public SchedulyAppointmentDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyAppointmentDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_appointment;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyAppointmentDbContext(options);
    }
}
