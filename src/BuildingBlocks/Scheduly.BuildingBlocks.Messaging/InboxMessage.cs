using Microsoft.EntityFrameworkCore;

namespace Scheduly.BuildingBlocks.Messaging;

public sealed class InboxMessage
{
    public Guid EventId { get; set; }

    public string Type { get; set; } = string.Empty;

    public DateTimeOffset ProcessedAt { get; set; }
}

public static class InboxModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<InboxMessage>(entity =>
        {
            entity.ToTable("inbox_message");
            entity.HasKey(row => row.EventId);
            entity.Property(row => row.EventId).ValueGeneratedNever();
            entity.Property(row => row.Type).HasMaxLength(200).IsRequired();
            entity.Property(row => row.ProcessedAt).HasColumnType("timestamptz");
        });
    }
}

public static class PostgresErrors
{
    public static bool IsUnique(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres && postgres.SqlState == "23505")
            {
                return true;
            }
        }

        return false;
    }
}
