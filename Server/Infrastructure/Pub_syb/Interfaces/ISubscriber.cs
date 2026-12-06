using Server.Domain.Models.Events;

namespace Server.Infrastructure.Pub_syb;

public interface ISubscriber
{
    string Name { get; }
    Task HandleAsync(Event eventMessage);
}