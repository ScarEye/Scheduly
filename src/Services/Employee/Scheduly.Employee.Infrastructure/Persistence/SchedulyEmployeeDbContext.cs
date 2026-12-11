using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Employee.Application.Tenancy;
using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Infrastructure.Persistence;

public sealed class SchedulyEmployeeDbContext : DbContext
{
    private readonly ITenantContext _tenant;

    public SchedulyEmployeeDbContext(DbContextOptions<SchedulyEmployeeDbContext> options, ITenantContext tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId ?? Guid.Empty;

    public DbSet<EmployeeProfile> Employees => Set<EmployeeProfile>();

    public DbSet<WeeklyHours> WeeklyHours => Set<WeeklyHours>();

    public DbSet<BreakPeriod> Breaks => Set<BreakPeriod>();

    public DbSet<Holiday> Holidays => Set<Holiday>();

    public DbSet<TimeOffEntry> TimeOff => Set<TimeOffEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<EmployeeProfile>(entity =>
        {
            entity.ToTable("employees");
            entity.HasKey(employee => employee.Id);
            entity.Property(employee => employee.Id).ValueGeneratedNever();
            entity.Property(employee => employee.Name).HasMaxLength(120).IsRequired();
            entity.Property(employee => employee.Email).HasMaxLength(256).IsRequired();
            entity.Property(employee => employee.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(employee => employee.CreatedAt).HasColumnType("timestamptz");
            entity.HasIndex(employee => new { employee.BusinessId, employee.Email }).IsUnique();
            entity.HasIndex(employee => new { employee.BusinessId, employee.IdentityUserId });
            entity.HasQueryFilter(employee => CurrentBusinessId != Guid.Empty && employee.BusinessId == CurrentBusinessId);
            entity.HasMany(employee => employee.Hours).WithOne().HasForeignKey(hours => hours.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(employee => employee.Breaks).WithOne().HasForeignKey(period => period.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(employee => employee.Holidays).WithOne().HasForeignKey(holiday => holiday.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(employee => employee.TimeOff).WithOne().HasForeignKey(timeOff => timeOff.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(employee => employee.Hours).HasField("_hours").UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.Navigation(employee => employee.Breaks).HasField("_breaks").UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.Navigation(employee => employee.Holidays).HasField("_holidays").UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.Navigation(employee => employee.TimeOff).HasField("_timeOff").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        OutboxModel.Configure(builder);

        builder.Entity<WeeklyHours>(entity =>
        {
            entity.ToTable("weekly_hours");
            entity.HasKey(hours => hours.Id);
            entity.Property(hours => hours.Id).ValueGeneratedNever();
            entity.Property(hours => hours.Day).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(hours => new { hours.EmployeeId, hours.Day }).IsUnique();
            entity.HasQueryFilter(hours => CurrentBusinessId != Guid.Empty && hours.BusinessId == CurrentBusinessId);
        });

        builder.Entity<BreakPeriod>(entity =>
        {
            entity.ToTable("breaks");
            entity.HasKey(period => period.Id);
            entity.Property(period => period.Id).ValueGeneratedNever();
            entity.Property(period => period.Day).HasConversion<string>().HasMaxLength(16);
            entity.HasQueryFilter(period => CurrentBusinessId != Guid.Empty && period.BusinessId == CurrentBusinessId);
        });

        builder.Entity<Holiday>(entity =>
        {
            entity.ToTable("holidays");
            entity.HasKey(holiday => holiday.Id);
            entity.Property(holiday => holiday.Id).ValueGeneratedNever();
            entity.Property(holiday => holiday.Name).HasMaxLength(80);
            entity.HasIndex(holiday => new { holiday.EmployeeId, holiday.Date }).IsUnique();
            entity.HasQueryFilter(holiday => CurrentBusinessId != Guid.Empty && holiday.BusinessId == CurrentBusinessId);
        });

        builder.Entity<TimeOffEntry>(entity =>
        {
            entity.ToTable("time_off");
            entity.HasKey(timeOff => timeOff.Id);
            entity.Property(timeOff => timeOff.Id).ValueGeneratedNever();
            entity.Property(timeOff => timeOff.Note).HasMaxLength(200);
            entity.Property(timeOff => timeOff.StartsAt).HasColumnType("timestamptz");
            entity.Property(timeOff => timeOff.EndsAt).HasColumnType("timestamptz");
            entity.HasQueryFilter(timeOff => CurrentBusinessId != Guid.Empty && timeOff.BusinessId == CurrentBusinessId);
        });

        SnakeCase.Apply(builder);
    }
}

public sealed class SchedulyEmployeeDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SchedulyEmployeeDbContext>
{
    public SchedulyEmployeeDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyEmployeeDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_employee;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyEmployeeDbContext(options, new DesignTimeTenant());
    }

    private sealed class DesignTimeTenant : ITenantContext
    {
        public Guid? UserId => null;

        public Guid? BusinessId => null;

        public bool IsOwner => false;
    }
}
