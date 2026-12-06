using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Server.Application.Cluster;
using Server.Application.DTO;
using Server.Application.Repositories;
using Server.Application.Services.EventPublisher;
using Server.Domain.Events;
using Server.Domain.Exceptions;
using Server.Infrastructure.Pub_syb.Publisher.interfaces;
using Xunit;

namespace Tests;

public class EventManagementServiceTests
{
    private readonly Mock<IEventBus> _eventBusMock;
    private readonly Mock<ILogger<EventManagementService>>  _eventLoggerMock;
    private readonly Mock<IRegistrationRepository> _registrationRepositoryMock;
    private readonly Mock<IEventRepository> _eventRepositoryMock;
    private readonly Mock<ITicketRepository> _ticketRepositoryMock;
    private readonly Mock<IEventPublisher> _eventPublisherMock;
    private readonly Mock<IConsensusGate>  _consensusGateMock;
    private readonly EventManagementService _service;
    
    public EventManagementServiceTests()
    {
        _eventBusMock = new Mock<IEventBus>();
        _eventRepositoryMock  = new Mock<IEventRepository>();
        _eventLoggerMock  = new Mock<ILogger<EventManagementService>>();
        _registrationRepositoryMock = new Mock<IRegistrationRepository>();
        _ticketRepositoryMock = new Mock<ITicketRepository>();
        _eventPublisherMock =  new Mock<IEventPublisher>();
        _consensusGateMock = new Mock<IConsensusGate>();
        
        _consensusGateMock
            .Setup(x => x.ProposeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProposalResult(
                Achieved: true,
                Version: 1,
                LeaderId: 1,
                YesVotes: 3,
                NoVotes: 0,
                NoResponse: 0,
                Majority: 2,
                TotalNodes: 3,
                Reason: string.Empty));
        
        _service = new EventManagementService(_eventRepositoryMock.Object,
            _registrationRepositoryMock.Object,
            _ticketRepositoryMock.Object,
            _eventBusMock.Object,
            _eventPublisherMock.Object,
            _eventLoggerMock.Object,
            _consensusGateMock.Object);
    }
    
    [Fact]
    public async Task CreateEvent_WithValidData_ShouldCreateEventAndPublishEvent()
    {
        // Arrange (Подготовка данных)
        var command = new CreateEventCommand(
            Title: "Tech Conference 2026",
            StartDate: DateTime.UtcNow.AddDays(10),
            VenueId: Guid.NewGuid(),
            MaxCapacity: 100
        );

        // Act (Выполнение действия)
        var eventId = await _service.CreateEventAsync(command);

        // Assert (Проверка результатов)
        eventId.Should().NotBeEmpty();
        
        _eventBusMock.Verify(bus => bus.PublishAsync(
            It.Is<EventCreatedEvent>(e => e.EventId == eventId && e.Title == command.Title)
        ), Times.Once);
    }
    
    
    [Fact]
    public async Task RegisterParticipant_WhenEventDoesNotExist_ShouldThrowNotFoundException()
    {
        // Arrange
        var nonExistingEventId = Guid.NewGuid();
        var command = new RegisterParticipantCommand(
            EventId: nonExistingEventId,
            ParticipantId: Guid.NewGuid()
        );

        // Act
        Func<Task> act = async () => await _service.RegisterParticipantAsync(command);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage($"Мероприятие с ID {nonExistingEventId} не найдено.");

        _eventBusMock.Verify(bus => bus.PublishAsync(It.IsAny<ParticipantRegisteredEvent>()), Times.Never);
    }
    
    [Fact]
    public async Task CreateEvent_WithInvalidMaxCapacity_ShouldThrowValidationException()
    {
        // Arrange
        var command = new CreateEventCommand(
            Title: "Invalid Event",
            StartDate: DateTime.UtcNow.AddDays(5),
            VenueId: Guid.NewGuid(),
            MaxCapacity: -10 // Ошибка: вместимость должна быть > 0
        );

        // Act
        Func<Task> act = async () => await _service.CreateEventAsync(command);

        // Assert
        await act.Should().ThrowAsync<ValidationException>()
            .WithMessage("Вместимость мероприятия должна быть больше 0.");

        _eventBusMock.Verify(bus => bus.PublishAsync(It.IsAny<EventCreatedEvent>()), Times.Never);
    }
    
    [Fact]
    public async Task CreateEvent_WhenEventBusFails_ShouldThrowNetworkCommunicationException()
    {
        // Arrange
        var command = new CreateEventCommand(
            Title: "Event with Network Issue",
            StartDate: DateTime.UtcNow.AddDays(10),
            VenueId: Guid.NewGuid(),
            MaxCapacity: 50
        );

        _eventBusMock
            .Setup(bus => bus.PublishAsync(It.IsAny<EventCreatedEvent>()))
            .ThrowsAsync(new NetworkCommunicationException("Сервер сообщений недоступен или произошла ошибка сети."));

        // Act
        Func<Task> act = async () => await _service.CreateEventAsync(command);

        // Assert
        await act.Should().ThrowAsync<NetworkCommunicationException>()
            .WithMessage("Сервер сообщений недоступен или произошла ошибка сети.");
    }
}