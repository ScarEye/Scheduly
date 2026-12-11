using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;

namespace Scheduly.Notification.Infrastructure.Persistence;

public sealed class DeliveryRow
{
    public Guid Id { get; set; }

    public Guid BusinessId { get; set; }

    public Guid AppointmentId { get; set; }

    public Guid EventId { get; set; }

    public string TemplateKey { get; set; } = string.Empty;

    public string DestinationHash { get; set; } = string.Empty;

    public string DestinationRedacted { get; set; } = string.Empty;

    public string Status { get; set; } = "pending";

    public int Attempts { get; set; }

    public string? LastErrorCode { get; set; }

    public DateTimeOffset? DueAt { get; set; }

    public int? LeadMinutes { get; set; }

    public string? SensitiveBody { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }
}

public sealed class SchedulyNotificationDbContext : DbContext
{
    private readonly IQueryTenant _tenant;

    public SchedulyNotificationDbContext(DbContextOptions<SchedulyNotificationDbContext> options)
        : this(options, EmptyTenant.Instance)
    {
    }

    public SchedulyNotificationDbContext(DbContextOptions<SchedulyNotificationDbContext> options, IQueryTenant tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId;

    public DbSet<DeliveryRow> Deliveries => Set<DeliveryRow>();

    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<DeliveryRow>(entity =>
        {
            entity.ToTable("delivery");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.TemplateKey).HasMaxLength(64).IsRequired();
            entity.Property(row => row.DestinationHash).HasMaxLength(64).IsRequired();
            entity.Property(row => row.DestinationRedacted).HasMaxLength(200).IsRequired();
            entity.Property(row => row.Status).HasMaxLength(16).IsRequired();
            entity.Property(row => row.LastErrorCode).HasMaxLength(64);
            entity.Property(row => row.CreatedAt).HasColumnType("timestamptz");
            entity.Property(row => row.SentAt).HasColumnType("timestamptz");
            entity.Property(row => row.DueAt).HasColumnType("timestamptz");
            entity.Property(row => row.SensitiveBody).HasComment(
                "Rendered message for SMTP retry. May contain a guest management token. Do not log this column. Cleared after the delivery is sent or dead-lettered.");
            entity.HasIndex(row => new { row.EventId, row.TemplateKey }).IsUnique();
            entity.HasIndex(row => new { row.AppointmentId, row.LeadMinutes })
                .IsUnique()
                .HasFilter("template_key = 'guest-reminder' AND status = 'pending'");
            entity.HasIndex(row => new { row.Status, row.DueAt });
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        InboxModel.Configure(builder);
        SnakeCase.Apply(builder);
        builder.Entity<DeliveryRow>().ToTable("delivery");
    }

    private sealed class EmptyTenant : IQueryTenant
    {
        public static readonly EmptyTenant Instance = new();

        public Guid BusinessId => Guid.Empty;

        public void Use(Guid businessId) => _ = businessId;
    }
}

public sealed class SchedulyNotificationDbContextFactory : IDesignTimeDbContextFactory<SchedulyNotificationDbContext>
{
    public SchedulyNotificationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyNotificationDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_notification;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyNotificationDbContext(options);
    }
}
