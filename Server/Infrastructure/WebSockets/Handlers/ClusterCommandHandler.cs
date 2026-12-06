using System.Text.Json;
using Server.Application.Cluster;
using Server.Infrastructure.WebSockets.Abstractions;

// Добавьте using и namespace такие же, как в остальных обработчиках (IWebSocketCommandHandler).

public class ClusterCommandRequest
{
    public string? Command { get; set; }
}

/// <summary>
/// Управление кластером из клиента. Примеры payload:
///   { "command": "status" }
///   { "command": "fail 5" }
///   { "command": "propose IssueTicket RegistrationStatus=TicketIssued" }
///   { "command": "experiment 4" }
/// </summary>
public class ClusterCommandHandler : IWebSocketCommandHandler
{
    public string ActionName => "ClusterCommand";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var request = payload.Deserialize<ClusterCommandRequest>(JsonOptions);
        if (request is null || string.IsNullOrWhiteSpace(request.Command))
            throw new ArgumentException("Invalid payload format: ожидается { \"command\": \"status\" }");

        var commands = serviceProvider.GetRequiredService<ClusterCommands>();
        var output = await commands.ExecuteAsync(request.Command, cancellationToken);

        return new { Output = output };
    }
}
