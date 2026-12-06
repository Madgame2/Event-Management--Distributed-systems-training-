using Server.Application.Cluster;
using Server.Application.DTO;
using Server.Application.Repositories;
using Server.Domain.Events;
using Server.Domain.Exceptions;
using Server.Domain.Models;
using Server.Domain.Models.Enums;
using Server.Infrastructure.Pub_syb.Publisher.interfaces;

namespace Server.Application.Services.EventPublisher;

public class EventManagementService : IDisposable
{
    
    private readonly SemaphoreSlim _mutex = new(1, 1);

    private readonly IEventRepository _eventRepository;
    private readonly IRegistrationRepository _registrationRepository;
    private readonly ITicketRepository _ticketRepository;
    private readonly IEventBus _eventBus;
    private readonly IEventPublisher _eventBusPublisher;
    private readonly ILogger<EventManagementService> _logger;
    private readonly IConsensusGate _consensus;

    public EventManagementService(
        IEventRepository eventRepository,
        IRegistrationRepository registrationRepository,
        ITicketRepository ticketRepository,
        IEventBus eventBus,
        IEventPublisher eventBusPublisher,
        ILogger<EventManagementService> logger,
        IConsensusGate consensusGate)
    {
        _eventRepository = eventRepository;
        _registrationRepository = registrationRepository;
        _ticketRepository = ticketRepository;
        _eventBus = eventBus;
        _eventBusPublisher = eventBusPublisher;
        _logger = logger;
        _consensus = consensusGate;
    }
    
    private async Task EnsureConsensusAsync(string operation, string payload)
    {
        var r = await _consensus.ProposeAsync(operation, payload);
        if (!r.Achieved)
            throw new InvalidOperationDomainException(
                $"Консенсус не достигнут: YES = {r.YesVotes}, необходимо {r.Majority} из {r.TotalNodes}. {r.Reason}");
    }
    
    public async Task<Guid> CreateEventAsync(
        CreateEventCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Title))
            throw new ValidationException(
                "Название мероприятия не может быть пустым.");

        if (command.MaxCapacity <= 0)
            throw new ValidationException(
                "Вместимость мероприятия должна быть больше 0.");

        if (command.StartDate <= DateTime.UtcNow)
            throw new ValidationException(
                "Дата начала мероприятия должна быть в будущем.");

        await EnsureConsensusAsync("CreateEvent", command.Title);
        
        var @event = new Event(
            Guid.NewGuid(),
            command.Title,
            command.StartDate,
            command.VenueId,
            command.MaxCapacity);

        await _eventRepository.AddAsync(@event);
        await _eventRepository.SaveChangesAsync();
        
        await _eventBus.PublishAsync(new EventCreatedEvent(
            @event.Id,
            @event.Title,
            @event.StartDate,
            @event.VenueId,
            @event.MaxCapacity));

        await _eventBusPublisher.PublishEventAsync(
            eventType: "EventCreated",
            entityId: @event.VenueId,
            data: new Dictionary<string, object>
            {
                { "EventId", @event.Id },
                { "Title", @event.Title },
                { "StartDate", @event.StartDate },
                { "MaxCapacity", @event.MaxCapacity }
            });
        
        return @event.Id;
    }
    

    public async Task<Guid> RegisterParticipantAsync(
        RegisterParticipantCommand command)
    {
        var @event =
            await _eventRepository.GetByIdWithRegistrationsAsync(
                command.EventId)
            ?? throw new NotFoundException(
                $"Мероприятие с ID {command.EventId} не найдено.");

        await EnsureConsensusAsync("RegisterParticipant", $"event={command.EventId}, participant={command.ParticipantId}");
        
        try
        {
            var registration =
                @event.RegisterParticipant(command.ParticipantId);

            await _registrationRepository.AddAsync(registration);

            await _eventRepository.SaveChangesAsync();

            await _eventBus.PublishAsync(new ParticipantRegisteredEvent(
                registration.Id,
                registration.EventId,
                registration.ParticipantId,
                registration.RegisteredAt));

            await _eventBusPublisher.PublishEventAsync(
                eventType: "PartisapentRegisted",
                entityId: @event.VenueId,
                data: new Dictionary<string, object>
                {
                    { "EventId", @event.Id },
                    { "Title", @event.Title },
                    { "StartDate", @event.StartDate },
                    { "MaxCapacity", @event.MaxCapacity }
                });
            
            return registration.Id;
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationDomainException(ex.Message);
        }
    }

    
    public async Task CancelRegistrationAsync(
        CancelRegistrationCommand command)
    {
        var @event =
            await _eventRepository.GetByRegistrationIdAsync(
                command.RegistrationId)
            ?? throw new NotFoundException(
                $"Регистрация с ID {command.RegistrationId} не найдена.");

        var registration = @event.Registrations
            .First(r => r.Id == command.RegistrationId);

        if (registration.Status == RegistrationStatus.Cancelled)
            throw new InvalidOperationDomainException(
                "Регистрация уже была отменена ранее.");

        await EnsureConsensusAsync("CancelRegistration", $"RegistrationStatus=Cancelled; registration={command.RegistrationId}");
        
        registration.Cancel();

        await _eventRepository.SaveChangesAsync();

        await _eventBus.PublishAsync(new RegistrationCancelledEvent(
            registration.Id,
            registration.EventId,
            registration.ParticipantId));
        
        await _eventBusPublisher.PublishEventAsync(
            eventType: "RegistrationCancelled",
            entityId: @event.VenueId,
            data: new Dictionary<string, object>
            {
                { "EventId", @event.Id },
                { "Title", @event.Title },
                { "StartDate", @event.StartDate },
                { "MaxCapacity", @event.MaxCapacity }
            });
    }
    
    public async Task<Guid> IssueTicketAsync(
        IssueTicketCommand command)
    {
        var registration =
            await _registrationRepository.GetByIdAsync(
                command.RegistrationId)
            ?? throw new NotFoundException(
                $"Регистрация с ID {command.RegistrationId} не найдена.");

        if (registration.Status == RegistrationStatus.Cancelled)
            throw new InvalidOperationDomainException(
                "Нельзя выписать билет для отмененной регистрации.");

        var existingTicket =
            await _ticketRepository.GetActiveByRegistrationIdAsync(
                command.RegistrationId);

        if (existingTicket is not null)
            throw new InvalidOperationDomainException(
                "Билет для данной регистрации уже выписан.");

        await EnsureConsensusAsync("IssueTicket", $"RegistrationStatus=TicketIssued; registration={command.RegistrationId}");
        
        var ticketCode =
            $"TICK-{Guid.NewGuid().ToString()[..8].ToUpperInvariant()}";

        var ticket = new Ticket(
            Guid.NewGuid(),
            registration.Id,
            ticketCode);

        await _ticketRepository.AddAsync(ticket);
        await _ticketRepository.SaveChangesAsync();

        await _eventBus.PublishAsync(new TicketIssuedEvent(
            ticket.Id,
            ticket.RegistrationId,
            ticket.TicketCode));

        await _eventBusPublisher.PublishEventAsync(
            eventType: "IssueTicket",
            entityId: ticket.Id,
            data: new Dictionary<string, object>
            {
                { "EventId", ticket.Id },
                { "Title", "IssueTicket" },
                { "ticketCode", ticket.TicketCode },
            });
        
        return ticket.Id;
    }

    public void Dispose()
    {
        _mutex.Dispose();
        GC.SuppressFinalize(this);
    }
}