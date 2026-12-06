using Server.Domain.Models;

namespace Server.Application.Repositories;


public interface IRegistrationRepository
{
    Task<Registration?> GetByIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Registration registration,
        CancellationToken cancellationToken = default);
    
    Task<bool> ExistsActiveAsync(
        Guid eventId,
        Guid participantId,
        CancellationToken cancellationToken = default);
}