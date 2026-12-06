namespace Server.Domain.Models;

public class AppliedReplicationChange
{
    public Guid OperationId { get; set; }

    public DateTime AppliedAtUtc { get; set; } = DateTime.UtcNow;
}