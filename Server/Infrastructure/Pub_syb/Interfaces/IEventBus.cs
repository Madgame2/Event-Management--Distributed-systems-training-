using Server.Domain.Models.Events;

namespace Server.Infrastructure.Pub_syb;

public interface IEventBus
{
    Task PublishAsync(Event eventMessage);
    void Subscribe(string eventType, Func<Event, Task> handler);
}