namespace Server.Infrastructure.WebSockets.Dispatcher;

public interface IWebSocketDispatcher
{
    Task<string> DispatchAsync(string jsonMessage, string clientId, CancellationToken cancellationToken = default);
}