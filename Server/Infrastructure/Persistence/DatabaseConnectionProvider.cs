using Server.Infrastructure.Persistence.Enums;

namespace Server.Infrastructure.Persistence;

public class DatabaseConnectionProvider
{
    private readonly IConfiguration _configuration;

    private int _activeRole = (int)DatabaseRole.Primary;

    public DatabaseConnectionProvider(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public DatabaseRole ActiveRole =>
        (DatabaseRole)Volatile.Read(ref _activeRole);

    public string GetActiveConnectionString()
    {
        string connectionName = ActiveRole switch
        {
            DatabaseRole.Primary => "PrimaryConnection",
            DatabaseRole.Replica => "ReplicaConnection",
            _ => throw new InvalidOperationException(
                "Неизвестная роль базы данных.")
        };

        return _configuration.GetConnectionString(connectionName)
               ?? throw new InvalidOperationException(
                   $"Не найдена строка подключения {connectionName}.");
    }

    public bool SwitchToReplica()
    {
        return Interlocked.CompareExchange(
            ref _activeRole,
            (int)DatabaseRole.Replica,
            (int)DatabaseRole.Primary
        ) == (int)DatabaseRole.Primary;
    }
    
    public void SwitchToPrimary()
    {
        Interlocked.Exchange(
            ref _activeRole,
            (int)DatabaseRole.Primary);
    }
}