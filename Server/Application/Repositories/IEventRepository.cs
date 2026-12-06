using Server.Domain.Models;

namespace Server.Application.Repositories;

public interface IEventRepository
{
    Task<Event?> GetByIdAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<Event?> GetByIdWithRegistrationsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Event @event,
        CancellationToken cancellationToken = default);
    
    Task<Event?> GetByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}