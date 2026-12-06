using Server.Domain.Models.Events;

namespace Server.Infrastructure.Pub_syb.Subscribers;

public class NotificationSubscriber : ISubscriber
{
    public string Name => "NotificationService";
    private readonly ILogger<NotificationSubscriber> _logger;

    public NotificationSubscriber(ILogger<NotificationSubscriber> logger) => _logger = logger;

    public async Task HandleAsync(Event eventMessage)
    {
        await Task.Delay(2000); // задержка 2 сек
        _logger.LogInformation($"[{Name}] SUCCESS: Notification sent for event {eventMessage.EventType}");
    }
}