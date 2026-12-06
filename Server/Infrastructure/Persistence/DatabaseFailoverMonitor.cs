using Microsoft.Data.SqlClient;
using Server.Infrastructure.Persistence.Enums;

namespace Server.Infrastructure.Persistence;


public sealed class DatabaseFailoverMonitor : BackgroundService
{
    private readonly DatabaseConnectionProvider _connectionProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseFailoverMonitor> _logger;

    public DatabaseFailoverMonitor(
        DatabaseConnectionProvider connectionProvider,
        IConfiguration configuration,
        ILogger<DatabaseFailoverMonitor> logger)
    {
        _connectionProvider = connectionProvider;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(5));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {

            if (_connectionProvider.ActiveRole != DatabaseRole.Primary)
                continue;

            bool primaryAvailable = await IsAvailableAsync(
                "PrimaryConnection",
                stoppingToken);

            if (primaryAvailable)
                continue;

            _logger.LogWarning(
                "Основная база Primary недоступна.");

            bool replicaAvailable = await IsAvailableAsync(
                "ReplicaConnection",
                stoppingToken);

            if (!replicaAvailable)
            {
                _logger.LogError(
                    "Резервная база Replica тоже недоступна.");
                continue;
            }

            if (_connectionProvider.SwitchToReplica())
            {
                _logger.LogWarning(
                    "Выполнено переключение на Replica.");
            }
        }
    }

    private async Task<bool> IsAvailableAsync(
        string connectionName,
        CancellationToken cancellationToken)
    {
        string? connectionString =
            _configuration.GetConnectionString(connectionName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _logger.LogError(
                "Не найдена строка подключения {ConnectionName}.",
                connectionName);

            return false;
        }

        try
        {
            await using var connection =
                new SqlConnection(connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";

            await command.ExecuteScalarAsync(cancellationToken);

            return true;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Проверка базы {ConnectionName} завершилась ошибкой.",
                connectionName);

            return false;
        }
    }
}