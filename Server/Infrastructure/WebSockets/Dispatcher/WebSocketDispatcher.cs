using System.Text.Json;
using Server.Infrastructure.WebSockets.Abstractions;
using Server.Infrastructure.WebSockets.Protocol;

namespace Server.Infrastructure.WebSockets.Dispatcher;

public class WebSocketDispatcher : IWebSocketDispatcher
{
    private readonly Dictionary<string, IWebSocketCommandHandler> _handlers;
    private readonly IServiceScopeFactory _scopeFactory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    
    public WebSocketDispatcher(IEnumerable<IWebSocketCommandHandler> handlers, IServiceScopeFactory scopeFactory)
    {
        _handlers = handlers.ToDictionary(h => h.ActionName, StringComparer.OrdinalIgnoreCase);
        _scopeFactory = scopeFactory;
    }

    public async Task<string> DispatchAsync(string jsonMessage, string clientId, CancellationToken cancellationToken = default)
    {
        string actionName = "Unknown";
        try
        {
            using var doc = JsonDocument.Parse(jsonMessage);
            var request = doc.RootElement.Deserialize<WebSocketRequest>(JsonOptions);
            
            if (request is null || string.IsNullOrWhiteSpace(request.Action))
            {
                LogState(clientId, "ParsingError", "START");
                var failResp = SerializeResponse(WebSocketResponse<object>.Fail("Missing or invalid 'action'"));
                LogState(clientId, "ParsingError", "END");
                return failResp;
            }

            actionName = request.Action;
            
            LogState(clientId, actionName, "START");
            
            if (!_handlers.TryGetValue(request.Action, out var handler))
            {
                var notFoundResp = SerializeResponse(WebSocketResponse<object>.Fail($"Action '{request.Action}' not registered"));
                LogState(clientId, actionName, "END (Not Registered)");
                return notFoundResp;
            }
            
            using var scope = _scopeFactory.CreateScope();
            var result = await handler.HandleAsync(request.Payload, scope.ServiceProvider, cancellationToken);

            var successResp = SerializeResponse(WebSocketResponse<object>.Success(result));
            
            LogState(clientId, actionName, "END");
            
            return successResp;
        }
        catch (Exception ex)
        {
            var errorResp = SerializeResponse(WebSocketResponse<object>.Fail(ex.Message));
            
            LogState(clientId, actionName, $"END (Error)");
            
            return errorResp;
        }
    }
    
    private void LogState(string clientId, string operation, string state)
    {
        // Получаем текущее время с миллисекундами
        string time = DateTime.Now.ToString("HH:mm:ss.fff");
        
        // Получаем идентификаторы потока (Thread) и задачи (Task)
        int threadId = Environment.CurrentManagedThreadId;
        string taskId = Task.CurrentId?.ToString() ?? "N/A";

        // Формируем строку и выводим в консоль
        Console.WriteLine($"[{time}] {clientId} [Task: {taskId}, Thread: {threadId}] → {state}: {operation}");
    }

    private static string SerializeResponse<T>(WebSocketResponse<T> response) =>
        JsonSerializer.Serialize(response, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
}