using Microsoft.EntityFrameworkCore;
using Server.Application.Repositories;
using Server.Domain.Models;
using Server.Domain.Models.Enums;
using Server.Infrastructure.Persistence;

namespace Server.Infrastructure.Repositories;

public sealed class RegistrationRepository : IRegistrationRepository
{
    private readonly AppDbContext _dbContext;

    public RegistrationRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Registration?> GetByIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Registrations
            .FirstOrDefaultAsync(
                r => r.Id == registrationId,
                cancellationToken);
    }
    
    public async Task AddAsync(
        Registration registration,
        CancellationToken cancellationToken = default)
    {
        await _dbContext.Registrations.AddAsync(
            registration,
            cancellationToken);
    }

    public Task<bool> ExistsActiveAsync(
        Guid eventId,
        Guid participantId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Registrations.AnyAsync(
            r => r.EventId == eventId
                 && r.ParticipantId == participantId
                 && r.Status == RegistrationStatus.Confirmed,
            cancellationToken);
    }
}