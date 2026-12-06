using Server.Domain.Models.Events;

namespace Server.Infrastructure.Pub_syb.Subscribers;

public class LoggerSubscriber : ISubscriber
{
    public string Name => "Logger";
    private readonly ILogger<LoggerSubscriber> _logger;

    public LoggerSubscriber(ILogger<LoggerSubscriber> logger) => _logger = logger;

    public async Task HandleAsync(Event eventMessage)
    {
        await Task.Delay(1000); // задержка 1 сек
        _logger.LogInformation($"[{Name}] SUCCESS: Processed event {eventMessage.EventType} at {eventMessage.Timestamp}");
    }
}