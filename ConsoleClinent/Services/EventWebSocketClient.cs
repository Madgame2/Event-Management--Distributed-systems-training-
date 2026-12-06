using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Server.Application.DTO;

namespace ConsoleClinet.Services;

public class EventWebSocketClient : IEventApiClient, IAsyncDisposable
{
    private readonly Uri _serverUri;
    private readonly ClientWebSocket _client = new();
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new() 
    { 
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase 
    };
    
    public EventWebSocketClient(Uri serverUri)
    {
        _serverUri = serverUri;
    }
    
    public async Task<string> ClusterCommandAsync(string command)
    {
        var raw = await SendRequestAsync("ClusterCommand", new { command });

        // сервер отвечает { "Output": "..." }; регистр букв зависит от настроек сериализации сервера
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name.Equals("output", StringComparison.OrdinalIgnoreCase))
                    return prop.Value.GetString() ?? string.Empty;
            }
        }

        return raw;
    }
    
    public async Task<string> SendCustomRequestAsync(string action, object payload)
    {
        await _semaphore.WaitAsync();
        try
        {
            await ConnectAsync();

            var requestEnvelope = new
            {
                action,
                payload
            };

            var jsonRequest = JsonSerializer.Serialize(requestEnvelope, _jsonOptions);
            var requestBytes = Encoding.UTF8.GetBytes(jsonRequest);

            await _client.SendAsync(
                new ArraySegment<byte>(requestBytes),
                WebSocketMessageType.Text,
                endOfMessage: true,
                CancellationToken.None
            );

            return await ReceiveResponseAsync();
        }
        finally
        {
            _semaphore.Release();
        }
    }
    
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (_client.State != WebSocketState.Open)
        {
            await _client.ConnectAsync(_serverUri, cancellationToken);
        }
    }
    
    public async Task<string> CreateEventAsync(CreateEventCommand command)
        => await SendRequestAsync("CreateEvent", command);

    public async Task<string> RegisterParticipantAsync(RegisterParticipantCommand command)
        => await SendRequestAsync("RegisterParticipant", command);

    public async Task<string> CancelRegistrationAsync(Guid registrationId)
        => await SendRequestAsync("CancelRegistration", new { RegistrationId = registrationId });

    public async Task<string> IssueTicketAsync(IssueTicketCommand command)
        => await SendRequestAsync("IssueTicket", command);

    private async Task<string> SendRequestAsync(string action, object payload)
    {
        await _semaphore.WaitAsync();
        try {
            await ConnectAsync();
            
            var requestEnvelope = new
            {
                action,
                payload
            };
            
            var jsonRequest = JsonSerializer.Serialize(requestEnvelope, _jsonOptions);
            var requestBytes = Encoding.UTF8.GetBytes(jsonRequest);
            
            await _client.SendAsync(
                new ArraySegment<byte>(requestBytes),
                WebSocketMessageType.Text,
                endOfMessage: true,
                CancellationToken.None
            );
            
            return await ReceiveResponseAsync();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private async Task<string> ReceiveResponseAsync()
    {
        var buffer = new byte[1024 * 4];
        using var ms = new MemoryStream();
        
        WebSocketReceiveResult result;
        do
        {
            result = await _client.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
            
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await _client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed by server", CancellationToken.None);
                throw new InvalidOperationException("WebSocket соединение было закрыто сервером.");
            }

            ms.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);
        
        var responseJson = Encoding.UTF8.GetString(ms.ToArray());

        using var doc = JsonDocument.Parse(responseJson);
        var root = doc.RootElement;

        string status = root.TryGetProperty("status", out var statusProp) ? statusProp.GetString() ?? "" : "";
        
        if (status.Equals("error", StringComparison.OrdinalIgnoreCase))
        {
            string errorMessage = root.TryGetProperty("error", out var errorProp) 
                ? errorProp.GetString() ?? "Неизвестная ошибка сервера" 
                : "Ошибка выполнения операции";

            throw new InvalidOperationException($"[WebSocket Error] {errorMessage}");
        }
        
        if (root.TryGetProperty("data", out var dataProp))
        {
            return dataProp.GetRawText();
        }

        return responseJson;
    }
    
    public async ValueTask DisposeAsync()
    {
        if (_client.State == WebSocketState.Open || _client.State == WebSocketState.CloseReceived)
        {
            await _client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client shutting down", CancellationToken.None);
        }
        _client.Dispose();
        _semaphore.Dispose();
    }
}