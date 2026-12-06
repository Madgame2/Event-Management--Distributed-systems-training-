using System;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Application.Cluster;

public enum NodeStatus { Available, Failed }

public enum NodeRole { Follower, Leader }

public enum ClusterMessageType
{
    Heartbeat,    // "ты жив?"
    Alive,        // ответ на heartbeat
    Coordinator,  // объявление нового лидера
    Propose,      // предложение значения от лидера
    Vote,         // ответ YES / NO
    Commit,       // решение принято большинством
    Ack,          // подтверждение
    Reject,       // отказ (например, устаревший term)
    Error         // ошибочное сообщение
}

public enum VoteKind { Yes, No, NoResponse }

/// <summary>Предлагаемое значение, например RegistrationStatus=TicketIssued.</summary>
public sealed record Proposal(long Version, string Operation, string Payload);

/// <summary>Сообщение между узлами.</summary>
public sealed record NodeMessage(
    ClusterMessageType Type,
    int FromId,
    int Term = 0,
    Proposal? Proposal = null,
    int? LeaderId = null,
    bool? VoteYes = null,
    string? Info = null,
    long Version = 0);

public sealed record NodeInfo(
    int Id,
    NodeStatus Status,
    NodeRole Role,
    int? LeaderId,
    int Term,
    long CommittedVersion);

public sealed record ProposalResult(
    bool Achieved,
    long Version,
    int LeaderId,
    int YesVotes,
    int NoVotes,
    int NoResponse,
    int Majority,
    int TotalNodes,
    string Reason)
{
    public static ProposalResult Failure(int leaderId, int totalNodes, string reason) =>
        new(false, 0, leaderId, 0, 0, 0, totalNodes / 2 + 1, totalNodes, reason);
}

public sealed class ClusterOptions
{
    public int NodeCount { get; init; } = 5;
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromMilliseconds(300);
    public bool LogHeartbeats { get; init; } = false;
}

/// <summary>Узел не ответил (отказ, таймаут, не зарегистрирован).</summary>
public sealed class NodeUnavailableException : Exception
{
    public int NodeId { get; }

    public NodeUnavailableException(int nodeId, string reason)
        : base($"Node {nodeId}: {reason}")
    {
        NodeId = nodeId;
    }
}

/// <summary>Через этот интерфейс бизнес-логика просит кластер принять решение.</summary>
public interface IConsensusGate
{
    Task<ProposalResult> ProposeAsync(string operation, string payload, CancellationToken ct = default);
}
