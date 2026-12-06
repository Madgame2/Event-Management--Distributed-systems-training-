using System.Net.WebSockets;
using System.Text;
using Server.Infrastructure.WebSockets.Dispatcher;

namespace Server.Infrastructure.WebSockets.Middleware;

public class WebSocketConnectionHandler
{
    private readonly IWebSocketDispatcher _dispatcher;
    
    private static int _clientCounter = 0;
    
    public WebSocketConnectionHandler(IWebSocketDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }
    
    public async Task HandleAsync(HttpContext context, WebSocket webSocket)
    {
        int currentClientId = Interlocked.Increment(ref _clientCounter);
        string clientId = $"Client {currentClientId}";
        
        var buffer = new byte[1024 * 4];

        while (webSocket.State == WebSocketState.Open)
        {
            var result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                break;
            }

            if (result.MessageType == WebSocketMessageType.Text)
            {
                var jsonMessage = Encoding.UTF8.GetString(buffer, 0, result.Count);
                string responseJson = await _dispatcher.DispatchAsync(jsonMessage, clientId);
                
                var responseBytes = Encoding.UTF8.GetBytes(responseJson);
                await webSocket.SendAsync(
                    new ArraySegment<byte>(responseBytes),
                    WebSocketMessageType.Text,
                    true,
                    CancellationToken.None
                );
            }
        }
    }
}