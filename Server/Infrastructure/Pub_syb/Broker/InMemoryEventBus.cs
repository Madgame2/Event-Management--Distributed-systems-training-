

using System.Collections.Concurrent;
using Server.Domain.Models.Events;
using Server.Infrastructure.Pub_syb;

namespace Server.Infrastructure.Pub_syb
{


    public class InMemoryEventBus : IEventBus
    {
        private readonly ConcurrentDictionary<string, List<Func<Event, Task>>> _subscriptions = new();
        private readonly ILogger<InMemoryEventBus> _logger;

        public InMemoryEventBus(ILogger<InMemoryEventBus> logger)
        {
            _logger = logger;
        }

        public void Subscribe(string eventType, Func<Event, Task> handler)
        {
            _subscriptions.GetOrAdd(eventType, _ => new List<Func<Event, Task>>()).Add(handler);
        }

        public async Task PublishAsync(Event eventMessage)
        {
            _logger.LogInformation(
                $"[Broker] Event received: {eventMessage.EventType} for Entity ID: {eventMessage.EntityId}");

            if (!_subscriptions.TryGetValue(eventMessage.EventType, out var handlers))
            {
                _logger.LogWarning($"[Broker] No subscribers found for event type: {eventMessage.EventType}");
                return;
            }

            foreach (var handler in handlers)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        // Имитация независимой асинхронной обработки
                        await handler(eventMessage);
                    }
                    catch (Exception ex)
                    {
                        // Обработка отказа Subscriber: брокер не должен падать
                        _logger.LogError(
                            $"[Broker ERROR] Subscriber failed to handle event {eventMessage.EventType}: {ex.Message}");
                    }
                });
            }
        }
    }
}