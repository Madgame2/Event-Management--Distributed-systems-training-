using System.Text.Json;
using Microsoft.Data.SqlClient;
using Server.Domain.Models;
using Server.Infrastructure.Persistence.Enums;

namespace Server.Infrastructure.Persistence;

public sealed class ReplicationWorker : BackgroundService
{
    private readonly string _primary;
    private readonly string _replica;
    private readonly DatabaseConnectionProvider _provider;
    private readonly ILogger<ReplicationWorker> _logger;

    public ReplicationWorker(
        IConfiguration configuration,
        DatabaseConnectionProvider provider,
        ILogger<ReplicationWorker> logger)
    {
        _primary = configuration.GetConnectionString("PrimaryConnection")
            ?? throw new InvalidOperationException(
                "Не задан PrimaryConnection.");

        _replica = configuration.GetConnectionString("ReplicaConnection")
            ?? throw new InvalidOperationException(
                "Не задан ReplicaConnection.");

        _provider = provider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TryEnsureJournalAsync(_primary, stoppingToken);
                await TryEnsureJournalAsync(_replica, stoppingToken);

                bool primaryAvailable =
                    await CanConnectAsync(_primary, stoppingToken);

                bool replicaAvailable =
                    await CanConnectAsync(_replica, stoppingToken);

                if (!primaryAvailable && replicaAvailable)
                {
                    _provider.SwitchToReplica();

                    _logger.LogWarning(
                        "Primary недоступен. Активная база: Replica.");
                }
                else if (primaryAvailable && replicaAvailable)
                {
                    bool reverseSync = await SyncAsync(
                        _replica, "Replica",
                        _primary, stoppingToken);

                    bool forwardSync = await SyncAsync(
                        _primary, "Primary",
                        _replica, stoppingToken);

                    if (reverseSync && forwardSync &&
                        _provider.ActiveRole == DatabaseRole.Replica)
                    {
                        _provider.SwitchToPrimary();

                        _logger.LogInformation(
                            "Primary восстановлен. Синхронизация завершена.");
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Ошибка фоновой репликации.");
            }

            await Task.Delay(
                TimeSpan.FromSeconds(3),
                stoppingToken);
        }
    }
    
    private async Task<bool> TryEnsureJournalAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        try
        {
            await EnsureJournalAsync(connectionString, cancellationToken);
            return true;
        }
        catch (SqlException ex)
        {
            _logger.LogWarning(
                ex,
                "Не удалось подготовить журнал репликации для базы.");
            return false;
        }
    }

    private static async Task EnsureJournalAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        const string sql = """
            IF OBJECT_ID(N'dbo.ReplicationChanges', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ReplicationChanges
                (
                    Id uniqueidentifier NOT NULL PRIMARY KEY,
                    OperationId uniqueidentifier NOT NULL,
                    SourceNode nvarchar(20) NOT NULL,
                    EntityType nvarchar(50) NOT NULL,
                    EntityId uniqueidentifier NOT NULL,
                    Operation nvarchar(20) NOT NULL,
                    Payload nvarchar(max) NOT NULL,
                    CreatedAtUtc datetime2 NOT NULL
                );

                CREATE UNIQUE INDEX IX_ReplicationChanges_OperationId
                    ON dbo.ReplicationChanges(OperationId);
            END;

            IF OBJECT_ID(N'dbo.AppliedReplicationChanges', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.AppliedReplicationChanges
                (
                    OperationId uniqueidentifier NOT NULL PRIMARY KEY,
                    AppliedAtUtc datetime2 NOT NULL
                );
            END;
            """;

        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<bool> CanConnectAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var command =
                new SqlCommand("SELECT 1", connection);

            await command.ExecuteScalarAsync(cancellationToken);
            return true;
        }
        catch (SqlException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private async Task<bool> SyncAsync(
        string sourceConnectionString,
        string sourceNode,
        string targetConnectionString,
        CancellationToken cancellationToken)
    {
        try
        {
            var changes = new List<ReplicationChange>();

            await using (var connection =
                new SqlConnection(sourceConnectionString))
            {
                await connection.OpenAsync(cancellationToken);

                const string sql = """
                    SELECT Id, OperationId, SourceNode, EntityType,
                           EntityId, Operation, Payload, CreatedAtUtc
                    FROM dbo.ReplicationChanges
                    WHERE SourceNode = @sourceNode
                    ORDER BY CreatedAtUtc, Id;
                    """;

                await using var command = new SqlCommand(sql, connection);
                command.Parameters.AddWithValue("@sourceNode", sourceNode);

                await using var reader =
                    await command.ExecuteReaderAsync(cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    changes.Add(new ReplicationChange
                    {
                        Id = reader.GetGuid(0),
                        OperationId = reader.GetGuid(1),
                        SourceNode = reader.GetString(2),
                        EntityType = reader.GetString(3),
                        EntityId = reader.GetGuid(4),
                        Operation = reader.GetString(5),
                        Payload = reader.GetString(6),
                        CreatedAtUtc = reader.GetDateTime(7)
                    });
                }
            }

            foreach (var change in changes)
            {
                await ApplyChangeAsync(
                    targetConnectionString,
                    change,
                    cancellationToken);
            }

            return true;
        }
        catch (Exception ex)
            when (ex is SqlException
                  or InvalidOperationException
                  or JsonException
                  or FormatException)
        {
            _logger.LogWarning(
                ex,
                "Синхронизация {SourceNode} не завершена.",
                sourceNode);

            return false;
        }
    }

    private static async Task ApplyChangeAsync(
        string connectionString,
        ReplicationChange change,
        CancellationToken cancellationToken)
    {
        await using var connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync(
                cancellationToken);

        try
        {
            await using (var check = new SqlCommand(
                """
                SELECT COUNT_BIG(*)
                FROM dbo.AppliedReplicationChanges
                WHERE OperationId = @id;
                """,
                connection, transaction))
            {
                check.Parameters.AddWithValue("@id", change.OperationId);

                var alreadyApplied = (long)(
                    await check.ExecuteScalarAsync(cancellationToken)
                    ?? 0L);

                if (alreadyApplied > 0)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }
            }

            switch (change.EntityType)
            {
                case nameof(Event):
                {
                    var x = JsonSerializer.Deserialize<EventPayload>(
                        change.Payload)
                        ?? throw new InvalidOperationException(
                            "Некорректный Event payload.");

                    await ExecuteAsync(connection, transaction, """
                        UPDATE dbo.Events
                        SET Title = @title,
                            StartDate = @startDate,
                            VenueId = @venueId,
                            MaxCapacity = @capacity
                        WHERE Id = @id;

                        IF @@ROWCOUNT = 0
                            INSERT INTO dbo.Events
                                (Id, Title, StartDate, VenueId, MaxCapacity)
                            VALUES
                                (@id, @title, @startDate, @venueId, @capacity);
                        """, cancellationToken,
                        ("@id", x.Id),
                        ("@title", x.Title),
                        ("@startDate", x.StartDate),
                        ("@venueId", x.VenueId),
                        ("@capacity", x.MaxCapacity));
                    break;
                }

                case nameof(Registration):
                {
                    var x = JsonSerializer.Deserialize<RegistrationPayload>(
                        change.Payload)
                        ?? throw new InvalidOperationException(
                            "Некорректный Registration payload.");

                    await ExecuteAsync(connection, transaction, """
                        UPDATE dbo.Registrations
                        SET EventId = @eventId,
                            ParticipantId = @participantId,
                            Status = @status,
                            RegisteredAt = @registeredAt
                        WHERE Id = @id;

                        IF @@ROWCOUNT = 0
                            INSERT INTO dbo.Registrations
                                (Id, EventId, ParticipantId, Status, RegisteredAt)
                            VALUES
                                (@id, @eventId, @participantId, @status, @registeredAt);
                        """, cancellationToken,
                        ("@id", x.Id),
                        ("@eventId", x.EventId),
                        ("@participantId", x.ParticipantId),
                        ("@status", x.Status),
                        ("@registeredAt", x.RegisteredAt));
                    break;
                }

                case nameof(Ticket):
                {
                    var x = JsonSerializer.Deserialize<TicketPayload>(
                        change.Payload)
                        ?? throw new InvalidOperationException(
                            "Некорректный Ticket payload.");

                    await ExecuteAsync(connection, transaction, """
                        UPDATE dbo.Tickets
                        SET RegistrationId = @registrationId,
                            TicketCode = @ticketCode,
                            Status = @status
                        WHERE Id = @id;

                        IF @@ROWCOUNT = 0
                            INSERT INTO dbo.Tickets
                                (Id, RegistrationId, TicketCode, Status)
                            VALUES
                                (@id, @registrationId, @ticketCode, @status);
                        """, cancellationToken,
                        ("@id", x.Id),
                        ("@registrationId", x.RegistrationId),
                        ("@ticketCode", x.TicketCode),
                        ("@status", x.Status));
                    break;
                }

                default:
                    throw new InvalidOperationException(
                        $"Неизвестный тип сущности: {change.EntityType}");
            }

            await using (var mark = new SqlCommand(
                """
                INSERT INTO dbo.AppliedReplicationChanges
                    (OperationId, AppliedAtUtc)
                VALUES (@id, SYSUTCDATETIME());
                """,
                connection, transaction))
            {
                mark.Parameters.AddWithValue("@id", change.OperationId);
                await mark.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static async Task ExecuteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var command =
            new SqlCommand(sql, connection, transaction);

        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed record EventPayload(
        Guid Id,
        string Title,
        DateTime StartDate,
        Guid VenueId,
        int MaxCapacity);

    private sealed record RegistrationPayload(
        Guid Id,
        Guid EventId,
        Guid ParticipantId,
        int Status,
        DateTime RegisteredAt);

    private sealed record TicketPayload(
        Guid Id,
        Guid RegistrationId,
        string TicketCode,
        int Status);
}