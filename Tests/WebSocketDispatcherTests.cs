using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Server.Infrastructure.WebSockets.Abstractions;
using Server.Infrastructure.WebSockets.Dispatcher;
using Server.Infrastructure.WebSockets.Protocol;
using Xunit;

namespace Tests;

public class WebSocketDispatcherTests
{
    private IWebSocketDispatcher SetupDispatcher(params IWebSocketCommandHandler[] handlers)
    {
        var services = new ServiceCollection();
        foreach (var handler in handlers)
        {
            services.AddSingleton(handler);
        }
        var serviceProvider = services.BuildServiceProvider();
        var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();

        return new WebSocketDispatcher(handlers, scopeFactory);
    }
    
    [Fact]
    public async Task Test1_SingleClient_NormalProcessing()
    {
        // Arrange
        var dispatcher = SetupDispatcher(new FastTestHandler());
        string request = """{ "action": "FastAction", "payload": {} }""";

        // Act
        string response = await dispatcher.DispatchAsync(request, "Client 1");

        // Assert
        Assert.Contains(@"""status"":""success""", response);
    }


    [Fact]
    public async Task Test2_TwoClients_ShouldProcessBoth()
    {
        // Arrange
        var dispatcher = SetupDispatcher(new FastTestHandler());
        string request1 = """{ "action": "FastAction", "payload": {} }""";
        string request2 = """{ "action": "FastAction", "payload": {} }""";

        // Act
        var task1 = dispatcher.DispatchAsync(request1, "Client 1");
        var task2 = dispatcher.DispatchAsync(request2, "Client 2");
        
        var responses = await Task.WhenAll(task1, task2);

        // Assert
        Assert.Contains(@"""status"":""success""", responses[0]);
        Assert.Contains(@"""status"":""success""", responses[1]);
    }
    
    [Fact]
    public async Task Test3_ParallelProcessing_Client2FinishesBeforeClient1()
    {
        // Arrange
        var dispatcher = SetupDispatcher(new DelayTestHandler(), new FastTestHandler());
        string slowRequest = """{ "action": "SlowAction", "payload": {} }""";
        string fastRequest = """{ "action": "FastAction", "payload": {} }""";

        var stopwatch = new Stopwatch();
        stopwatch.Start();

        Task<string> client1Task = dispatcher.DispatchAsync(slowRequest, "Client 1");

        await Task.Delay(100);

        string client2Response = await dispatcher.DispatchAsync(fastRequest, "Client 2");
        var client2Time = stopwatch.Elapsed; 

        string client1Response = await client1Task;
        var client1Time = stopwatch.Elapsed; 

        stopwatch.Stop();

        // Assert
        Assert.Contains(@"""status"":""success""", client1Response);
        Assert.Contains(@"""status"":""success""", client2Response);
        
        Assert.True(client2Time < client1Time, $"Client 2 finished at {client2Time.TotalSeconds}s, Client 1 at {client1Time.TotalSeconds}s");
    }
    
    [Fact]
    public async Task Test4_RaceCondition_AnalyzeSharedResource()
    {
        // Arrange
        var raceHandler = new RaceConditionHandler();
        var dispatcher = SetupDispatcher(raceHandler);
        string request = """{ "action": "RaceAction", "payload": {} }""";

        Task<string> client1Task = dispatcher.DispatchAsync(request, "Client 1");
        Task<string> client2Task = dispatcher.DispatchAsync(request, "Client 2");

        await Task.WhenAll(client1Task, client2Task);

        // Assert: Анализируем состояние общего ресурса
        // Ожидалось, что билетов будет 0. Но из-за Race Condition их стало -1!
        Assert.Equal(-1, raceHandler.AvailableTickets);
    }
}

// ---------------------------------------------------------
// Вспомогательные обработчики для тестов (Mocks)
// ---------------------------------------------------------

public class FastTestHandler : IWebSocketCommandHandler
{
    public string ActionName => "FastAction";
    public Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken ct) 
        => Task.FromResult<object>(new { Message = "Done fast" });
}

public class DelayTestHandler : IWebSocketCommandHandler
{
    public string ActionName => "SlowAction";
    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken ct)
    {
        await Task.Delay(10000, ct); 
        return new { Message = "Done slow" };
    }
}

public class RaceConditionHandler : IWebSocketCommandHandler
{
    public string ActionName => "RaceAction";
    
    public int AvailableTickets = 1; 

    public async Task<object> HandleAsync(JsonElement payload, IServiceProvider serviceProvider, CancellationToken ct)
    {
        if (AvailableTickets > 0)
        {
            await Task.Delay(50, ct);

            AvailableTickets--;
            return new { Success = true, TicketsLeft = AvailableTickets };
        }
        
        return new { Success = false, Error = "No tickets left" };
    }
}