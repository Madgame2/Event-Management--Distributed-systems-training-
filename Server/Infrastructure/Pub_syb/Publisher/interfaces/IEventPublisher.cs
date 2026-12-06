namespace Server.Infrastructure.Pub_syb.Publisher.interfaces;

public interface IEventPublisher
{
    Task PublishEventAsync(string eventType, Guid entityId, Dictionary<string, object>? data = null);
}