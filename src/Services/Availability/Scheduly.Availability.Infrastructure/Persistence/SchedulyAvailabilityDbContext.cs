using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;

namespace Scheduly.Availability.Infrastructure.Persistence;

public sealed class ProjectedBusiness
{
    public Guid BusinessId { get; set; }

    public string TimeZoneId { get; set; } = string.Empty;

    public bool AcceptsBookings { get; set; }

    public int MinimumNoticeMinutes { get; set; }

    public int MaximumAdvanceDays { get; set; }

    public int SlotGridMinutes { get; set; }

    public string HoursJson { get; set; } = "[]";

    public bool HoursKnown { get; set; }

    public bool PolicyKnown { get; set; }

    public DateTimeOffset? HoursAt { get; set; }

    public DateTimeOffset? PolicyAt { get; set; }

    public DateTimeOffset? StatusAt { get; set; }
}

public sealed class ProjectedEmployee
{
    public Guid EmployeeId { get; set; }

    public Guid BusinessId { get; set; }

    public bool Active { get; set; }

    public string WeeklyHoursJson { get; set; } = "[]";

    public string BreaksJson { get; set; } = "[]";

    public string HolidaysJson { get; set; } = "[]";

    public string TimeOffJson { get; set; } = "[]";

    public bool ScheduleKnown { get; set; }

    public DateTimeOffset? ScheduleAt { get; set; }

    public DateTimeOffset? ActiveAt { get; set; }
}

public sealed class ProjectedService
{
    public Guid ServiceId { get; set; }

    public Guid BusinessId { get; set; }

    public bool Active { get; set; }

    public bool Flexible { get; set; }

    public int? FixedMinutes { get; set; }

    public int? MinimumMinutes { get; set; }

    public int? MaximumMinutes { get; set; }

    public int? StepMinutes { get; set; }

    public int BufferBeforeMinutes { get; set; }

    public int BufferAfterMinutes { get; set; }

    public string EmployeeIdsJson { get; set; } = "[]";

    public bool TimingKnown { get; set; }

    public DateTimeOffset? TimingAt { get; set; }

    public DateTimeOffset? AssignmentsAt { get; set; }
}

public sealed class ProjectedBlock
{
    public Guid AppointmentId { get; set; }

    public Guid BusinessId { get; set; }

    public Guid EmployeeId { get; set; }

    public DateTimeOffset BlockedStart { get; set; }

    public DateTimeOffset BlockedEnd { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class BlockStream
{
    public Guid BusinessId { get; set; }

    public Guid EmployeeId { get; set; }

    public bool Copied { get; set; }
}

public sealed class SchedulyAvailabilityDbContext : DbContext
{
    private readonly IQueryTenant _tenant;

    public SchedulyAvailabilityDbContext(DbContextOptions<SchedulyAvailabilityDbContext> options)
        : this(options, EmptyTenant.Instance)
    {
    }

    public SchedulyAvailabilityDbContext(DbContextOptions<SchedulyAvailabilityDbContext> options, IQueryTenant tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId;

    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    public DbSet<ProjectedBusiness> Businesses => Set<ProjectedBusiness>();

    public DbSet<ProjectedEmployee> Employees => Set<ProjectedEmployee>();

    public DbSet<ProjectedService> Services => Set<ProjectedService>();

    public DbSet<ProjectedBlock> Blocks => Set<ProjectedBlock>();

    public DbSet<BlockStream> BlockStreams => Set<BlockStream>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        InboxModel.Configure(builder);

        builder.Entity<ProjectedBusiness>(entity =>
        {
            entity.ToTable("projected_business");
            entity.HasKey(row => row.BusinessId);
            entity.Property(row => row.BusinessId).ValueGeneratedNever();
            entity.Property(row => row.TimeZoneId).HasMaxLength(80);
            entity.Property(row => row.HoursJson).HasColumnType("jsonb");
            entity.Property(row => row.HoursAt).HasColumnType("timestamptz");
            entity.Property(row => row.PolicyAt).HasColumnType("timestamptz");
            entity.Property(row => row.StatusAt).HasColumnType("timestamptz");
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        builder.Entity<ProjectedEmployee>(entity =>
        {
            entity.ToTable("projected_employee");
            entity.HasKey(row => row.EmployeeId);
            entity.Property(row => row.EmployeeId).ValueGeneratedNever();
            entity.Property(row => row.WeeklyHoursJson).HasColumnType("jsonb");
            entity.Property(row => row.BreaksJson).HasColumnType("jsonb");
            entity.Property(row => row.HolidaysJson).HasColumnType("jsonb");
            entity.Property(row => row.TimeOffJson).HasColumnType("jsonb");
            entity.Property(row => row.ScheduleAt).HasColumnType("timestamptz");
            entity.Property(row => row.ActiveAt).HasColumnType("timestamptz");
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        builder.Entity<ProjectedService>(entity =>
        {
            entity.ToTable("projected_service");
            entity.HasKey(row => row.ServiceId);
            entity.Property(row => row.ServiceId).ValueGeneratedNever();
            entity.Property(row => row.EmployeeIdsJson).HasColumnType("jsonb");
            entity.Property(row => row.TimingAt).HasColumnType("timestamptz");
            entity.Property(row => row.AssignmentsAt).HasColumnType("timestamptz");
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        builder.Entity<ProjectedBlock>(entity =>
        {
            entity.ToTable("projected_block");
            entity.HasKey(row => row.AppointmentId);
            entity.Property(row => row.AppointmentId).ValueGeneratedNever();
            entity.Property(row => row.BlockedStart).HasColumnType("timestamptz");
            entity.Property(row => row.BlockedEnd).HasColumnType("timestamptz");
            entity.Property(row => row.OccurredAt).HasColumnType("timestamptz");
            entity.HasIndex(row => new { row.BusinessId, row.EmployeeId });
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        builder.Entity<BlockStream>(entity =>
        {
            entity.ToTable("block_stream");
            entity.HasKey(row => new { row.BusinessId, row.EmployeeId });
            entity.Property(row => row.Copied).HasDefaultValue(false);
            entity.HasQueryFilter(row => CurrentBusinessId == Guid.Empty || row.BusinessId == CurrentBusinessId);
        });

        SnakeCase.Apply(builder);
    }

    private sealed class EmptyTenant : IQueryTenant
    {
        public static readonly EmptyTenant Instance = new();

        public Guid BusinessId => Guid.Empty;

        public void Use(Guid businessId) => _ = businessId;
    }
}

public sealed class SchedulyAvailabilityDbContextFactory : IDesignTimeDbContextFactory<SchedulyAvailabilityDbContext>
{
    public SchedulyAvailabilityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyAvailabilityDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_availability;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyAvailabilityDbContext(options);
    }
}
