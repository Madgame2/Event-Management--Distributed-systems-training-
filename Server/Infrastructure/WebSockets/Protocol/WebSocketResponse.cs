using System.Text.Json.Serialization;

namespace Server.Infrastructure.WebSockets.Protocol;

public record WebSocketResponse<T>(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("data")] T? Data,
    [property: JsonPropertyName("error")] string? Error = null
)
{
    public static WebSocketResponse<T> Success(T data) => new("success", data);
    public static WebSocketResponse<object> Ok() => new("success", new { });
    public static WebSocketResponse<object> Fail(string error) => new("error", null, error);
}