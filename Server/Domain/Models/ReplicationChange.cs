namespace Server.Domain.Models;

public class ReplicationChange
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OperationId { get; set; }

    public string SourceNode { get; set; } = null!;

    public string EntityType { get; set; } = null!;

    public Guid EntityId { get; set; }

    public string Operation { get; set; } = null!;

    public string Payload { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}