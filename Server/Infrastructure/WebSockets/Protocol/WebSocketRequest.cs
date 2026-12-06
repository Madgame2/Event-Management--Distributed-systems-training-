using System.Text.Json;
using System.Text.Json.Serialization;

namespace Server.Infrastructure.WebSockets.Protocol;

public record WebSocketRequest(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("payload")] JsonElement Payload
);