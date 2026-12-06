using Server.Domain.Models.Events;

namespace Server.Infrastructure.Pub_syb.Subscribers;

public class StockServiceSubscriber : ISubscriber
{
    public string Name => "StockService";
    private readonly ILogger<StockServiceSubscriber> _logger;
    public bool IsAvailable { get; set; } = true; // Для симуляции отказа из Части 3

    public StockServiceSubscriber(ILogger<StockServiceSubscriber> logger) => _logger = logger;

    public async Task HandleAsync(Event eventMessage)
    {
        if (!IsAvailable)
        {
            throw new InvalidOperationException($"{Name} is UNAVAILABLE!");
        }

        await Task.Delay(3000); // задержка 3 сек
        _logger.LogInformation($"[{Name}] SUCCESS: Stock updated for event {eventMessage.EventType}");
    }
}