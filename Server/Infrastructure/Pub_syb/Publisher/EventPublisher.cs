using Server.Domain.Models.Events;
using Server.Infrastructure.Pub_syb.Publisher.interfaces;

namespace Server.Infrastructure.Pub_syb.Publisher;

public class EventPublisher : IEventPublisher
{
    private readonly IEventBus _eventBus;
    private readonly ILogger<EventPublisher> _logger;

    public EventPublisher(IEventBus eventBus, ILogger<EventPublisher> logger)
    {
        _eventBus = eventBus;
        _logger = logger;
    }

    public async Task PublishEventAsync(string eventType, Guid entityId, Dictionary<string, object>? data = null)
    {
        var eventMessage = new Event
        {
            EventType = eventType,
            EntityId = entityId,
            Timestamp = DateTime.Now,
            Data = data ?? new()
        };

        _logger.LogInformation($"[Publisher] Publishing event: {eventType}");
        await _eventBus.PublishAsync(eventMessage);
    }
}