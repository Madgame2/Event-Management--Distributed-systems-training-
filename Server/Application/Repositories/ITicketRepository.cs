using Server.Domain.Models;

namespace Server.Application.Repositories;

public interface ITicketRepository
{
    Task<Ticket?> GetByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Ticket ticket,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);

    Task<Ticket?> GetActiveByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);
}