using Server.Application.Handlers;
using Server.Infrastructure.WebSockets.Abstractions;
using Server.Infrastructure.WebSockets.Dispatcher;
using Server.Infrastructure.WebSockets.Handlers;
using Server.Infrastructure.WebSockets.Middleware;

namespace Server.Infrastructure.WebSockets.Extentions;

public static class WebSocketServiceCollectionExtensions
{
    public static IServiceCollection AddWebSocketInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IWebSocketDispatcher, WebSocketDispatcher>();
        services.AddSingleton<WebSocketConnectionHandler>();

        // Регистрация всех команд
        services.AddSingleton<IWebSocketCommandHandler, CreateEventHandler>();
        services.AddSingleton<IWebSocketCommandHandler, RegisterParticipantHandler>();
        services.AddSingleton<IWebSocketCommandHandler, CancelRegistrationHandler>();
        services.AddSingleton<IWebSocketCommandHandler, IssueTicketHandler>();
        services.AddSingleton<IWebSocketCommandHandler, GetServerTimeHandler>();
        services.AddSingleton<IWebSocketCommandHandler, ClusterCommandHandler>();

        return services;
    }
    
    public static IEndpointRouteBuilder MapWebSocketServer(this IEndpointRouteBuilder endpoints, string pattern = "/ws")
    {
        endpoints.Map(pattern, async (HttpContext context, WebSocketConnectionHandler handler) =>
        {
            if (context.WebSockets.IsWebSocketRequest)
            {
                using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
                await handler.HandleAsync(context, webSocket);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
            }
        });

        return endpoints;
    }
}