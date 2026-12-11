using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Business.Application.Tenancy;
using Scheduly.Business.Domain;

namespace Scheduly.Business.Infrastructure.Persistence;

public sealed class SchedulyBusinessDbContext : DbContext
{
    private readonly ITenantContext _tenant;

    public SchedulyBusinessDbContext(DbContextOptions<SchedulyBusinessDbContext> options, ITenantContext tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId ?? Guid.Empty;

    public DbSet<BusinessProfile> Businesses => Set<BusinessProfile>();

    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<BusinessProfile>(entity =>
        {
            entity.ToTable("businesses");
            entity.HasKey(profile => profile.Id);
            entity.Property(profile => profile.Id).ValueGeneratedNever();
            entity.Property(profile => profile.Name).HasMaxLength(120).IsRequired();
            entity.Property(profile => profile.Slug).HasMaxLength(63).IsRequired();
            entity.Property(profile => profile.Description).HasMaxLength(2000);
            entity.Property(profile => profile.TimeZoneId).HasMaxLength(64).IsRequired();
            entity.Property(profile => profile.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(profile => profile.CreatedAt).HasColumnType("timestamptz");
            entity.Property(profile => profile.UpdatedAt).HasColumnType("timestamptz");
            entity.HasIndex(profile => profile.Slug).IsUnique();
            entity.HasQueryFilter(profile => CurrentBusinessId != Guid.Empty && profile.Id == CurrentBusinessId);
            entity.HasMany(profile => profile.Hours)
                .WithOne()
                .HasForeignKey(hours => hours.BusinessId)
                .OnDelete(DeleteBehavior.ClientCascade);
            entity.Navigation(profile => profile.Hours).HasField("_hours").UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.OwnsOne(profile => profile.Policy, policy =>
            {
                policy.Property(item => item.ReminderLeadMinutes).HasDefaultValue(BookingPolicy.DefaultReminderLeadMinutes);
            });
        });

        OutboxModel.Configure(builder);

        builder.Entity<OpeningHours>(entity =>
        {
            entity.ToTable("opening_hours");
            entity.HasKey(hours => hours.Id);
            entity.Property(hours => hours.Id).ValueGeneratedNever();
            entity.Property(hours => hours.Day).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(hours => new { hours.BusinessId, hours.Day }).IsUnique();
            entity.HasQueryFilter(hours => CurrentBusinessId != Guid.Empty && hours.BusinessId == CurrentBusinessId);
        });

        SnakeCase.Apply(builder);
    }
}

public sealed class SchedulyBusinessDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SchedulyBusinessDbContext>
{
    public SchedulyBusinessDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyBusinessDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_business;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyBusinessDbContext(options, new DesignTimeTenant());
    }

    private sealed class DesignTimeTenant : ITenantContext
    {
        public Guid? UserId => null;

        public Guid? BusinessId => null;

        public bool IsPlatformAdmin => false;
    }
}
