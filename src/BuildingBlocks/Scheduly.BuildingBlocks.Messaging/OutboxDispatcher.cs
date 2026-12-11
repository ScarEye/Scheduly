using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Scheduly.BuildingBlocks.Messaging;

public sealed class OutboxDispatcher(IConfiguration configuration, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PublishedRetention = TimeSpan.FromDays(7);

    private RabbitPublisher? _publisher;
    private DateTimeOffset _nextPurgeUtc;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        OutboxMetrics.Touch();
        var database = configuration.GetConnectionString("Database");
        var rabbit = configuration.GetConnectionString("RabbitMQ");
        if (string.IsNullOrWhiteSpace(database) || string.IsNullOrWhiteSpace(rabbit))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await DispatchOnceAsync(database, rabbit, stoppingToken);
                if (published == 0)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Outbox dispatch will retry.");
                await DelayQuietly(stoppingToken);
            }
        }
    }

    private async Task<int> DispatchOnceAsync(string database, string rabbit, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(cancellationToken);
        OutboxMetrics.RecordUnpublishedAge(await UnpublishedAgeSecondsAsync(connection, cancellationToken));
        if (_nextPurgeUtc <= DateTimeOffset.UtcNow)
        {
            await PurgePublishedAsync(connection, cancellationToken);
            _nextPurgeUtc = DateTimeOffset.UtcNow.AddMinutes(10);
        }

        var batch = await LeaseBatchAsync(connection, cancellationToken);
        if (batch.Count == 0)
        {
            return 0;
        }

        var published = new List<Guid>();
        Guid? failed = null;
        string? error = null;
        foreach (var message in batch)
        {
            try
            {
                var body = EventJson.EnvelopeBytes(
                    message.Id,
                    message.Type,
                    message.Version,
                    message.OccurredAt,
                    message.CorrelationId,
                    message.Payload);
                _publisher ??= new RabbitPublisher(rabbit);
                await _publisher.PublishAsync(message.Type, message.CorrelationId, message.Id, body, cancellationToken);
                published.Add(message.Id);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed = message.Id;
                error = exception.Message;
                break;
            }
        }

        if (published.Count > 0)
        {
            await MarkPublishedAsync(connection, published, cancellationToken);
        }

        if (failed is Guid failedId)
        {
            await ScheduleRetryAsync(connection, failedId, error ?? "Publish failed.", cancellationToken);
            logger.LogWarning("Outbox message {EventId} stayed unpublished because the broker did not accept it.", failedId);
        }

        var held = published.ToHashSet();
        if (failed is Guid blocked)
        {
            held.Add(blocked);
        }

        var releasable = batch.Select(row => row.Id).Where(id => !held.Contains(id)).ToArray();
        if (releasable.Length > 0)
        {
            await ReleaseLeaseAsync(connection, releasable, cancellationToken);
        }

        return published.Count;
    }

    private static async Task<double> UnpublishedAgeSecondsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT EXTRACT(EPOCH FROM (now() - MIN(occurred_at)))
            FROM outbox_message
            WHERE published_at IS NULL
            """,
            connection);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? 0d : Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<List<Pending>> LeaseBatchAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        const string sql = """
            SELECT id, type, version, payload::text, correlation_id, occurred_at
            FROM outbox_message
            WHERE published_at IS NULL
              AND next_attempt_at <= now()
              AND (lease_until IS NULL OR lease_until < now())
            ORDER BY created_at
            LIMIT 20
            FOR UPDATE SKIP LOCKED
            """;
        var batch = new List<Pending>();
        await using (var select = new NpgsqlCommand(sql, connection, transaction))
        await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                batch.Add(new Pending(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetFieldValue<DateTimeOffset>(5)));
            }
        }

        if (batch.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return batch;
        }

        await using var lease = new NpgsqlCommand(
            "UPDATE outbox_message SET lease_until = now() + @lease WHERE id = ANY(@ids)",
            connection,
            transaction);
        lease.Parameters.AddWithValue("lease", Lease);
        lease.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = batch.Select(row => row.Id).ToArray() });
        await lease.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return batch;
    }

    private static async Task MarkPublishedAsync(NpgsqlConnection connection, List<Guid> ids, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE outbox_message SET published_at = now(), lease_until = NULL, last_error = NULL WHERE id = ANY(@ids)",
            connection);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ScheduleRetryAsync(NpgsqlConnection connection, Guid id, string error, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE outbox_message
            SET attempts = attempts + 1,
                next_attempt_at = now() + make_interval(secs => LEAST(30, power(2, attempts))::int),
                lease_until = NULL,
                last_error = left(@error, 2000)
            WHERE id = @id
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("error", error);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_publisher is not null)
        {
            await _publisher.DisposeAsync();
            _publisher = null;
        }
    }

    private static async Task ReleaseLeaseAsync(NpgsqlConnection connection, Guid[] ids, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE outbox_message SET lease_until = NULL WHERE published_at IS NULL AND id = ANY(@ids)",
            connection);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task PurgePublishedAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "DELETE FROM outbox_message WHERE published_at IS NOT NULL AND published_at < now() - make_interval(days => @days)",
            connection);
        command.Parameters.AddWithValue("days", (int)PublishedRetention.TotalDays);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task DelayQuietly(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private sealed record Pending(
        Guid Id,
        string Type,
        int Version,
        string Payload,
        string? CorrelationId,
        DateTimeOffset OccurredAt);
}
