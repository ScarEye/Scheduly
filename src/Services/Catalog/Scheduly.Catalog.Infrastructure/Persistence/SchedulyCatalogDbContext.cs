using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Catalog.Application.Tenancy;
using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.Infrastructure.Persistence;

public sealed class SchedulyCatalogDbContext : DbContext
{
    private readonly ITenantContext _tenant;

    public SchedulyCatalogDbContext(DbContextOptions<SchedulyCatalogDbContext> options, ITenantContext tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public Guid CurrentBusinessId => _tenant.BusinessId ?? Guid.Empty;

    public DbSet<ServiceOffering> Services => Set<ServiceOffering>();

    public DbSet<ServiceAssignment> Assignments => Set<ServiceAssignment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<ServiceOffering>(entity =>
        {
            entity.ToTable("services");
            entity.HasKey(service => service.Id);
            entity.Property(service => service.Id).ValueGeneratedNever();
            entity.Property(service => service.Name).HasMaxLength(120).IsRequired();
            entity.Property(service => service.Description).HasMaxLength(2000);
            entity.Property(service => service.DurationMode).HasConversion<string>().HasMaxLength(16);
            entity.Property(service => service.PriceMode).HasConversion<string>().HasMaxLength(16);
            entity.Property(service => service.Currency).HasMaxLength(3).IsRequired();
            entity.HasQueryFilter(service => CurrentBusinessId != Guid.Empty && service.BusinessId == CurrentBusinessId);
            entity.HasMany(service => service.Assignments).WithOne().HasForeignKey(assignment => assignment.ServiceId).OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(service => service.Assignments).HasField("_assignments").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        OutboxModel.Configure(builder);
        InboxModel.Configure(builder);

        builder.Entity<ServiceAssignment>(entity =>
        {
            entity.ToTable("service_assignments");
            entity.HasKey(assignment => assignment.Id);
            entity.Property(assignment => assignment.Id).ValueGeneratedNever();
            entity.HasIndex(assignment => new { assignment.ServiceId, assignment.EmployeeId }).IsUnique();
            entity.HasQueryFilter(assignment => CurrentBusinessId != Guid.Empty && assignment.BusinessId == CurrentBusinessId);
        });

        SnakeCase.Apply(builder);
    }
}

public sealed class SchedulyCatalogDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SchedulyCatalogDbContext>
{
    public SchedulyCatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyCatalogDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_catalog;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyCatalogDbContext(options, new DesignTimeTenant());
    }

    private sealed class DesignTimeTenant : ITenantContext
    {
        public Guid? UserId => null;

        public Guid? BusinessId => null;

        public bool IsOwner => false;
    }
}
