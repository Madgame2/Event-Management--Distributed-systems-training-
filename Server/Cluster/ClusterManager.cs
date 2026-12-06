using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Application.Cluster;

/// <summary>
/// Создаёт 5 узлов внутри одного процесса, запускает heartbeat-циклы
/// и является "входом" для бизнес-логики (IConsensusGate).
/// Registered as Singleton.
/// </summary>
public sealed class ClusterManager : IConsensusGate
{
    private readonly ClusterOptions _options;
    private readonly ClusterLogger _log;
    private readonly List<ClusterNode> _nodes = new();
    private readonly SemaphoreSlim _electionGate = new(1, 1);
    private readonly List<Task> _loops = new();
    private CancellationTokenSource? _cts;

    public ClusterManager(ClusterLogger log, ClusterOptions? options = null)
    {
        _log = log;
        _options = options ?? new ClusterOptions();

        if (_options.NodeCount < 1)
            throw new ArgumentException("Число узлов должно быть >= 1");

        var transport = new InMemoryTransport(_options.ResponseTimeout);
        var ids = Enumerable.Range(1, _options.NodeCount).ToList();

        foreach (var id in ids)
        {
            var node = new ClusterNode(id, ids, transport, _log, _options, _electionGate);
            transport.Register(node);
            _nodes.Add(node);
        }
    }

    public ClusterLogger Log => _log;
    public IReadOnlyList<ClusterNode> Nodes => _nodes;
    public int Majority => _nodes.Count / 2 + 1;
    public int AvailableCount => _nodes.Count(n => n.Status == NodeStatus.Available);
    public bool QuorumAvailable => AvailableCount >= Majority;

    /// <summary>Все доступные узлы с ролью Leader (в норме ровно один).</summary>
    public IReadOnlyList<ClusterNode> Leaders =>
        _nodes.Where(n => n.Status == NodeStatus.Available && n.Role == NodeRole.Leader).ToList();

    public ClusterNode? Leader =>
        Leaders.OrderByDescending(n => n.Term).ThenByDescending(n => n.Id).FirstOrDefault();

    public ClusterNode GetNode(int id) =>
        _nodes.FirstOrDefault(n => n.Id == id)
        ?? throw new ArgumentException($"Узел с ID {id} не существует (1..{_nodes.Count})");


    public async Task StartAsync(bool runHeartbeatLoops = true, CancellationToken ct = default)
    {
        if (_cts is not null) return;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;

        foreach (var n in _nodes)
            _log.Log($"Node {n.Id} → {n.Status.ToString().ToUpperInvariant()}");

        await ElectAsync(token);

        if (runHeartbeatLoops)
        {
            foreach (var n in _nodes)
                _loops.Add(Task.Run(() => n.RunHeartbeatLoopAsync(_options.HeartbeatInterval, token), token));
        }
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { await Task.WhenAll(_loops); }
        catch (OperationCanceledException) { }
    }


    public void FailNode(int id) => GetNode(id).Fail();

    public async Task RecoverNodeAsync(int id, CancellationToken ct = default)
    {
        var node = GetNode(id);
        if (node.Status == NodeStatus.Available) return;

        node.Recover();

        var leader = Leader;
        if (leader is null || node.Id > leader.Id)
        {
            // вернулся узел с большим ID → по правилу он должен стать лидером
            await node.StartElectionAsync(ct);
        }
        else
        {
            // иначе просто сообщаем ему, кто лидер
            await node.HandleAsync(new NodeMessage(
                ClusterMessageType.Coordinator, leader.Id, leader.Term,
                LeaderId: leader.Id, Version: leader.CommittedVersion));
        }
    }

    public void SetRejecting(int id, bool reject) =>
        GetNode(id).VotePolicy = reject ? _ => false : _ => true;

    public async Task ElectAsync(CancellationToken ct = default)
    {
        var initiator = _nodes.FirstOrDefault(n => n.Status == NodeStatus.Available);
        if (initiator is null)
        {
            _log.Log("Election aborted: нет доступных узлов");
            return;
        }

        await initiator.StartElectionAsync(ct);
        _log.Log($"Leaders count = {Leaders.Count}");
    }

    /// <summary>Возвращает все узлы в строй и проводит выборы (для экспериментов).</summary>
    public async Task ResetAsync(CancellationToken ct = default)
    {
        _log.Log("Cluster reset: все узлы возвращаются в AVAILABLE");
        foreach (var n in _nodes)
        {
            n.Recover();
            n.VotePolicy = _ => true;
        }
        await ElectAsync(ct);
    }

    // ───────────────────────── консенсус ─────────────────────────

    /// <summary>
    /// Вход для бизнес-логики. Никогда не бросает исключение из-за отказа узлов:
    /// при отсутствии большинства возвращает Achieved = false.
    /// </summary>
    public async Task<ProposalResult> ProposeAsync(
        string operation, string payload, CancellationToken ct = default)
    {
        try
        {
            var leader = await EnsureLeaderAsync(ct);
            if (leader is null)
            {
                _log.Log("CONSENSUS NOT ACHIEVED (нет доступного лидера)");
                return ProposalResult.Failure(-1, _nodes.Count, "нет доступных узлов и лидера");
            }

            return await leader.ProposeAsync(operation, payload, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Log($"Ошибка при предложении значения: {ex.Message}");
            return ProposalResult.Failure(-1, _nodes.Count, $"внутренняя ошибка: {ex.Message}");
        }
    }

    /// <summary>
    /// Если лидер отказал, а heartbeat-цикл ещё не заметил, любой доступный узел
    /// проверяет лидера прямо сейчас; при таймауте запускаются повторные выборы.
    /// </summary>
    private async Task<ClusterNode?> EnsureLeaderAsync(CancellationToken ct)
    {
        var leader = Leader;
        if (leader is not null) return leader;

        var follower = _nodes.FirstOrDefault(n => n.Status == NodeStatus.Available);
        if (follower is null) return null;

        await follower.CheckLeaderAsync(ct);
        return Leader;
    }


    public void LogState()
    {
        foreach (var n in _nodes)
        {
            var i = n.GetInfo();
            _log.Log($"Node {i.Id} [{i.Status.ToString().ToUpperInvariant()}, {i.Role.ToString().ToUpperInvariant()}] " +
                     $"term={i.Term}, version={i.CommittedVersion}");
        }
    }

    public string GetStatusText()
    {
        var sb = new StringBuilder();
        foreach (var n in _nodes)
        {
            var i = n.GetInfo();
            sb.AppendLine(
                $"Node {i.Id}: {i.Status.ToString().ToUpperInvariant()} / {i.Role.ToString().ToUpperInvariant()} " +
                $"(term {i.Term}, version {i.CommittedVersion})");
        }

        var leader = Leader;
        sb.AppendLine($"Leader: {(leader is null ? "нет" : $"Node {leader.Id}")}  |  Leaders: {Leaders.Count}");
        sb.AppendLine($"Available: {AvailableCount}/{_nodes.Count}  |  Majority: {Majority}  |  " +
                      $"Consensus: {(QuorumAvailable ? "ВОЗМОЖЕН" : "НЕВОЗМОЖЕН")}");
        return sb.ToString().TrimEnd();
    }
}
