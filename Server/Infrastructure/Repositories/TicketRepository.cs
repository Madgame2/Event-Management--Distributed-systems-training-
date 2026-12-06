using Microsoft.EntityFrameworkCore;
using Server.Application.Repositories;
using Server.Domain.Models;
using Server.Domain.Models.Enums;
using Server.Infrastructure.Persistence;

namespace Server.Infrastructure.Repositories;

public sealed class TicketRepository : ITicketRepository
{
    private readonly AppDbContext _dbContext;

    public TicketRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }
    
    public Task<Ticket?> GetActiveByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Tickets.FirstOrDefaultAsync(
            t => t.RegistrationId == registrationId
                 && t.Status == TicketStatus.Active,
            cancellationToken);
    }

    public Task<Ticket?> GetByRegistrationIdAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Tickets
            .FirstOrDefaultAsync(
                t => t.RegistrationId == registrationId,
                cancellationToken);
    }

    public async Task AddAsync(
        Ticket ticket,
        CancellationToken cancellationToken = default)
    {
        await _dbContext.Tickets.AddAsync(ticket, cancellationToken);
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return _dbContext.SaveChangesAsync(cancellationToken);
    }
}