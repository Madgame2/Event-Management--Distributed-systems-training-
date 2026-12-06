using Server.Application.Handlers;
using Server.Application.Repositories;
using Server.Application.Services.EventPublisher;
using Server.Application.Services.EventPublisher.Imp;
using Server.Domain.Events;
using Server.Infrastructure;
using Server.Infrastructure.Persistence;
using Server.Infrastructure.Repositories;
using Server.Infrastructure.WebSockets.Extentions;
using Microsoft.EntityFrameworkCore;
using Server.Application.Cluster;
using Server.Infrastructure.Pub_syb.Publisher;
using Server.Infrastructure.Pub_syb.Publisher.interfaces;
using Server.Infrastructure.Pub_syb.Subscribers;
using Server.Infrastructure.Pub_syb;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DatabaseConnectionProvider>();

builder.Services.AddDbContext<AppDbContext>((services, options) =>
{
    var provider =
        services.GetRequiredService<DatabaseConnectionProvider>();

    options.UseSqlServer(provider.GetActiveConnectionString());
});

builder.Services.AddHostedService<ReplicationWorker>();

builder.Services.AddScoped<IEventRepository, EventRepository>();
builder.Services.AddScoped<IRegistrationRepository, RegistrationRepository>();
builder.Services.AddScoped<ITicketRepository, TicketRepository>();

builder.Services.AddSingleton<Server.Infrastructure.Pub_syb.IEventBus, Server.Infrastructure.Pub_syb.InMemoryEventBus>();
builder.Services.AddSingleton<IEventPublisher, EventPublisher>();

builder.Services.AddSingleton<LoggerSubscriber>();
builder.Services.AddSingleton<StockServiceSubscriber>();
builder.Services.AddSingleton<NotificationSubscriber>();

builder.Services.AddScoped<EventManagementService>();
builder.Services.AddSingleton<Server.Application.Services.EventPublisher.IEventBus, Server.Application.Services.EventPublisher.Imp.InMemoryEventBus>();

builder.Services.AddScoped<IEventHandler<EventCreatedEvent>, LogEventCreatedHandler>();
builder.Services.AddScoped<IEventHandler<ParticipantRegisteredEvent>, SendEmailOnParticipantRegisteredHandler>(); 
builder.Services.AddScoped<IEventHandler<TicketIssuedEvent>, GenerateQrCodeOnTicketIssuedHandler>();
builder.Services.AddScoped<IEventHandler<RegistrationCancelledEvent>, LogRegistrationCancelledHandler>();

builder.Services.AddWebSocketInfrastructure();
builder.Services.AddOpenApi();

var logPath = Path.Combine(
    Environment.GetEnvironmentVariable("LOG_DIR") ?? AppContext.BaseDirectory,
    "cluster.log");

builder.Services.AddSingleton(new ClusterLogger(logPath, writeToConsole: true));
builder.Services.AddSingleton(new ClusterOptions());
builder.Services.AddSingleton<ClusterManager>();
builder.Services.AddSingleton<IConsensusGate>(sp => sp.GetRequiredService<ClusterManager>());
builder.Services.AddSingleton<ClusterCommands>();

var app = builder.Build();

await InitializeDatabasesAsync(app);

var eventBus = app.Services.GetRequiredService<Server.Infrastructure.Pub_syb.IEventBus>();
var loggerSub = app.Services.GetRequiredService<LoggerSubscriber>();
var stockSub = app.Services.GetRequiredService<StockServiceSubscriber>();
var notifSub = app.Services.GetRequiredService<NotificationSubscriber>();


eventBus.Subscribe("EventCreated", async e => await loggerSub.HandleAsync(e));
eventBus.Subscribe("PartisapentRegisted", async e => await loggerSub.HandleAsync(e));
eventBus.Subscribe("RegistrationCancelled", async e => await notifSub.HandleAsync(e));
eventBus.Subscribe("IssueTicket", async e => await stockSub.HandleAsync(e));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseWebSockets();

app.MapWebSocketServer("/ws");

await app.Services.GetRequiredService<ClusterManager>()
    .StartAsync(ct: app.Lifetime.ApplicationStopping);

app.Run();


static async Task InitializeDatabasesAsync(WebApplication app)
{
    var config = app.Services.GetRequiredService<IConfiguration>();
    var provider = app.Services.GetRequiredService<DatabaseConnectionProvider>();
    var logger = app.Services.GetRequiredService<ILogger<Program>>();

    foreach (var name in new[] { "PrimaryConnection", "ReplicaConnection" })
    {
        var connectionString = config.GetConnectionString(name)
                               ?? throw new InvalidOperationException($"Не найдена строка {name}.");

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = new AppDbContext(options, provider);
                await db.Database.EnsureCreatedAsync();
                logger.LogInformation("Схема {Name} готова", name);
                break;
            }
            catch (Exception ex) when (attempt < 10)
            {
                logger.LogWarning("{Name}: попытка {Attempt} не удалась ({Msg}), повтор через 3 с",
                    name, attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }
}
