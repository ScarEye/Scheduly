using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Infrastructure.Persistence;

public sealed class SchedulyIdentityDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public SchedulyIdentityDbContext(DbContextOptions<SchedulyIdentityDbContext> options)
        : base(options)
    {
    }

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<EmployeeInvitation> EmployeeInvitations => Set<EmployeeInvitation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        builder.Entity<Membership>(entity =>
        {
            entity.ToTable("memberships");
            entity.HasKey(membership => membership.Id);
            entity.Property(membership => membership.Id).ValueGeneratedNever();
            entity.Property(membership => membership.Role).HasConversion<string>().HasMaxLength(32);
            entity.Property(membership => membership.Status).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(membership => membership.UserId).IsUnique().HasFilter("business_id IS NULL");
            entity.HasIndex(membership => new { membership.UserId, membership.BusinessId }).IsUnique().HasFilter("business_id IS NOT NULL");
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(token => token.Id);
            entity.Property(token => token.Id).ValueGeneratedNever();
            entity.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.FamilyId);
            entity.Property(token => token.ExpiresAt).HasColumnType("timestamptz");
            entity.Property(token => token.CreatedAt).HasColumnType("timestamptz");
            entity.Property(token => token.RevokedAt).HasColumnType("timestamptz");
        });

        builder.Entity<EmployeeInvitation>(entity =>
        {
            entity.ToTable("employee_invitations");
            entity.HasKey(invitation => invitation.Id);
            entity.Property(invitation => invitation.Id).ValueGeneratedNever();
            entity.Property(invitation => invitation.Email).HasMaxLength(256).IsRequired();
            entity.Property(invitation => invitation.TokenHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(invitation => invitation.TokenHash).IsUnique();
            entity.Property(invitation => invitation.ExpiresAt).HasColumnType("timestamptz");
            entity.Property(invitation => invitation.ConsumedAt).HasColumnType("timestamptz");
            entity.Property(invitation => invitation.CreatedAt).HasColumnType("timestamptz");
        });

        SnakeCase.Apply(builder);
    }
}
