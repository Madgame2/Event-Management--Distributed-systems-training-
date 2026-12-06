using Microsoft.EntityFrameworkCore;
using Server.Application.Repositories;
using Server.Domain.Models;
using Server.Infrastructure.Persistence;

namespace Server.Infrastructure.Repositories;

public sealed class EventRepository : IEventRepository
{
    private readonly AppDbContext _dbContext;

    public EventRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Event?> GetByIdAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Events
            .FirstOrDefaultAsync(
                e => e.Id == eventId,
                cancellationToken);
    }

    public Task<Event?> GetByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Events
            .Include(e => e.Registrations)
            .FirstOrDefaultAsync(
                e => e.Registrations.Any(
                    r => r.Id == registrationId),
                cancellationToken);
    }
    
    public Task<Event?> GetByIdWithRegistrationsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Events
            .Include(e => e.Registrations)
            .FirstOrDefaultAsync(
                e => e.Id == eventId,
                cancellationToken);
    }

    public async Task AddAsync(
        Event @event,
        CancellationToken cancellationToken = default)
    {
        await _dbContext.Events.AddAsync(@event, cancellationToken);
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return _dbContext.SaveChangesAsync(cancellationToken);
    }
}