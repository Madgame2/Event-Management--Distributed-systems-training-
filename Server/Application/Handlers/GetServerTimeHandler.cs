using System.Text.Json;
using Server.Infrastructure.WebSockets.Abstractions;

namespace Server.Application.Handlers;

public class GetServerTimeHandler : IWebSocketCommandHandler
{
    public string ActionName => "GetServerTime";
    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        await Task.Delay(10000);
        var serverTimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new { ServerTimeMs = serverTimeMs };
    }
}