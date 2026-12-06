using System.Text.Json;
using Server.Application.DTO;
using Server.Application.Services.EventPublisher;
using Server.Infrastructure.WebSockets.Abstractions;

namespace Server.Infrastructure.WebSockets.Handlers;

public class CreateEventHandler : IWebSocketCommandHandler
{
    public string ActionName => "CreateEvent";
    
    private static readonly JsonSerializerOptions JsonOptions = new() 
    { 
        PropertyNameCaseInsensitive = true 
    };

    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var cmd = payload.Deserialize<CreateEventCommand>(JsonOptions);
        if (cmd is null) throw new ArgumentException("Invalid payload format");

        var service = serviceProvider.GetRequiredService<EventManagementService>();
        var id = await service.CreateEventAsync(cmd);
        return new { EventId = id };
    }
}