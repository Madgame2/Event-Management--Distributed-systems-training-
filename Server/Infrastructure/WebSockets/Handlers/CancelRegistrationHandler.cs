using System.Text.Json;
using Server.Application.DTO;
using Server.Application.Services.EventPublisher;
using Server.Infrastructure.WebSockets.Abstractions;

namespace Server.Infrastructure.WebSockets.Handlers;

public class CancelRegistrationHandler : IWebSocketCommandHandler
{
    public string ActionName => "CancelRegistration";

    private static readonly JsonSerializerOptions JsonOptions = new() 
    { 
        PropertyNameCaseInsensitive = true 
    };

    
    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var cmd = payload.Deserialize<CancelRegistrationCommand>(JsonOptions);
        if (cmd is null) throw new ArgumentException("Invalid payload format");

        var service = serviceProvider.GetRequiredService<EventManagementService>();
        await service.CancelRegistrationAsync(cmd);
        return new { };
    }
}