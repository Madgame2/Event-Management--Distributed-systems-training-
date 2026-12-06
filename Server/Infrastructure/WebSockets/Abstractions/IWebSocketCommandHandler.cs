using System.Text.Json;

namespace Server.Infrastructure.WebSockets.Abstractions;

public interface IWebSocketCommandHandler
{
    string ActionName { get; }
    Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}