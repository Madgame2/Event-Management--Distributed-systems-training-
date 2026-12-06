using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Application.Cluster;

/// <summary>
/// Один узел распределённой системы.
/// Правило выбора лидера: лидером становится доступный узел с наибольшим ID (Bully-подобная модель).
/// Term (номер эпохи) растёт при каждых выборах; сообщения с устаревшим term отвергаются,
/// поэтому вернувшийся "старый" лидер не может создать второго лидера.
/// </summary>
public sealed class ClusterNode
{
    private readonly object _sync = new();
    private readonly INodeTransport _transport;
    private readonly ClusterLogger _log;
    private readonly IReadOnlyList<int> _allIds;
    private readonly ClusterOptions _options;
    private readonly SemaphoreSlim _electionGate;          // общий для кластера: одни выборы за раз
    private readonly SemaphoreSlim _proposeLock = new(1, 1); // предложения лидера идут строго по очереди
    private readonly ConcurrentDictionary<int, NodeStatus> _peerView = new();

    public int Id { get; }
    public NodeStatus Status { get; private set; } = NodeStatus.Available;
    public NodeRole Role { get; private set; } = NodeRole.Follower;
    public int? LeaderId { get; private set; }
    public int Term { get; private set; }
    public long CommittedVersion { get; private set; }
    public string? CommittedValue { get; private set; }

    /// <summary>Правило голосования узла. По умолчанию голосует YES. Для экспериментов можно сделать _ => false.</summary>
    public Func<Proposal, bool> VotePolicy { get; set; } = _ => true;

    /// <summary>Что этот узел знает о других узлах.</summary>
    public IReadOnlyDictionary<int, NodeStatus> PeerView => _peerView;

    public ClusterNode(
        int id,
        IReadOnlyList<int> allIds,
        INodeTransport transport,
        ClusterLogger log,
        ClusterOptions options,
        SemaphoreSlim electionGate)
    {
        if (!allIds.Contains(id))
            throw new ArgumentException($"ID {id} отсутствует в списке узлов", nameof(id));

        Id = id;
        _allIds = allIds;
        _transport = transport;
        _log = log;
        _options = options;
        _electionGate = electionGate;

        foreach (var other in allIds.Where(x => x != id))
            _peerView[other] = NodeStatus.Available;
    }

    public NodeInfo GetInfo()
    {
        lock (_sync)
            return new NodeInfo(Id, Status, Role, LeaderId, Term, CommittedVersion);
    }
    
    public void Fail()
    {
        lock (_sync)
        {
            if (Status == NodeStatus.Failed) return;
            Status = NodeStatus.Failed;
        }
        _log.Log($"Node {Id} → FAILURE INJECTED (узел перестал отвечать)");
    }

    /// <summary>Возвращает узел в строй как Follower.</summary>
    public void Recover()
    {
        lock (_sync)
        {
            if (Status == NodeStatus.Available) return;
            Status = NodeStatus.Available;
            Role = NodeRole.Follower;
            LeaderId = null;
        }
        _log.Log($"Node {Id} → AVAILABLE (восстановлен, роль FOLLOWER)");
    }


    public Task<NodeMessage> HandleAsync(NodeMessage? message)
    {
        if (Status == NodeStatus.Failed)
            throw new NodeUnavailableException(Id, "узел в состоянии FAILED, ответа нет");

        if (message is null)
        {
            _log.Log($"Node {Id} → получено пустое сообщение, игнорируется");
            return Task.FromResult(Reply(ClusterMessageType.Error, info: "empty message"));
        }

        try
        {
            NodeMessage reply = message.Type switch
            {
                ClusterMessageType.Heartbeat   => Reply(ClusterMessageType.Alive, leaderId: LeaderId),
                ClusterMessageType.Coordinator => OnCoordinator(message),
                ClusterMessageType.Propose     => OnPropose(message),
                ClusterMessageType.Commit      => OnCommit(message),
                _ => InvalidMessage(message, "неподдерживаемый тип сообщения")
            };
            return Task.FromResult(reply);
        }
        catch (Exception ex)
        {
            _log.Log($"Node {Id} → ошибка обработки {message.Type} от Node {message.FromId}: {ex.Message}");
            return Task.FromResult(Reply(ClusterMessageType.Error, info: ex.Message));
        }
    }

    private NodeMessage OnCoordinator(NodeMessage msg)
    {
        if (msg.LeaderId is not int leaderId || !_allIds.Contains(leaderId))
            return InvalidMessage(msg, "некорректный ID лидера");

        bool accepted;
        bool synced = false;
        long syncedFrom = 0;
        NodeRole newRole;
        int term;

        lock (_sync)
        {
            accepted = msg.Term >= Term;
            if (accepted)
            {
                Term = msg.Term;
                LeaderId = leaderId;
                Role = leaderId == Id ? NodeRole.Leader : NodeRole.Follower;

                // догоняем самую свежую версию, известную при выборах
                if (msg.Version > CommittedVersion)
                {
                    synced = true;
                    syncedFrom = CommittedVersion;
                    CommittedVersion = msg.Version;
                }
            }
            newRole = Role;
            term = Term;
        }

        if (!accepted)
        {
            _log.Log($"Node {Id} → отклонил COORDINATOR от Node {msg.FromId}: устаревший term {msg.Term} < {term}");
            return Reply(ClusterMessageType.Reject, info: "stale term");
        }

        _log.Log($"Node {Id} → ROLE {newRole.ToString().ToUpperInvariant()} (leader = Node {leaderId}, term {term})");
        if (synced)
            _log.Log($"Node {Id} → SYNC Version {syncedFrom} → {msg.Version}");

        return Reply(ClusterMessageType.Ack);
    }

    private NodeMessage OnPropose(NodeMessage msg)
    {
        var p = msg.Proposal;
        if (p is null || string.IsNullOrWhiteSpace(p.Operation) || p.Version <= 0)
            return InvalidMessage(msg, "некорректное предложение");

        int term;
        long committed;
        lock (_sync)
        {
            term = Term;
            committed = CommittedVersion;
        }

        bool yes;
        string reason;
        if (msg.Term < term)
        {
            yes = false;
            reason = "устаревший term";
        }
        else if (p.Version <= committed)
        {
            yes = false;
            reason = $"устаревшая версия {p.Version} <= {committed}";
        }
        else if (!VotePolicy(p))
        {
            yes = false;
            reason = "предложение отклонено правилом узла";
        }
        else
        {
            yes = true;
            reason = "ok";
        }

        return Reply(ClusterMessageType.Vote, voteYes: yes, info: reason);
    }

    private NodeMessage OnCommit(NodeMessage msg)
    {
        var p = msg.Proposal;
        if (p is null)
            return InvalidMessage(msg, "COMMIT без предложения");

        lock (_sync)
        {
            if (p.Version > CommittedVersion)
            {
                CommittedVersion = p.Version;
                CommittedValue = $"{p.Operation}: {p.Payload}";
            }
        }

        _log.Log($"Node {Id} → COMMIT Version={p.Version}");
        return Reply(ClusterMessageType.Ack);
    }

    private NodeMessage InvalidMessage(NodeMessage msg, string reason)
    {
        _log.Log($"Node {Id} → ошибочное сообщение {msg.Type} от Node {msg.FromId}: {reason}");
        return Reply(ClusterMessageType.Error, info: reason);
    }

    private NodeMessage Reply(
        ClusterMessageType type, bool? voteYes = null, int? leaderId = null, string? info = null)
    {
        int term;
        long version;
        lock (_sync)
        {
            term = Term;
            version = CommittedVersion;
        }
        return new NodeMessage(type, Id, term, null, leaderId, voteYes, info, version);
    }

    // ───────────────────────── heartbeat ─────────────────────────

    /// <summary>
    /// Follower проверяет лидера. Если лидер не отвечает: HEARTBEAT TIMEOUT → FAILED → выборы.
    /// Возвращает true, если лидер жив (или проверка не нужна).
    /// </summary>
    public async Task<bool> CheckLeaderAsync(CancellationToken ct = default)
    {
        int? leaderId;
        int observedTerm;

        lock (_sync)
        {
            if (Status != NodeStatus.Available || Role == NodeRole.Leader)
                return true;
            leaderId = LeaderId;
            observedTerm = Term;
        }

        if (leaderId is null)
        {
            _log.Log($"Node {Id} → лидер неизвестен");
            await StartElectionAsync(observedTerm, ct);
            return false;
        }

        int lid = leaderId.Value;
        if (_options.LogHeartbeats)
            _log.Log($"Node {Id} → HEARTBEAT → Node {lid}");

        try
        {
            var resp = await _transport.SendAsync(Id, lid, new NodeMessage(ClusterMessageType.Heartbeat, Id), ct);

            if (resp.Type != ClusterMessageType.Alive)
                _log.Log($"Node {Id} → ошибочный ответ на heartbeat от Node {lid}: {resp.Type}");
            else if (_options.LogHeartbeats)
                _log.Log($"Node {lid} → ALIVE");

            return true;
        }
        catch (NodeUnavailableException)
        {
            _log.Log($"Node {Id} → HEARTBEAT → Node {lid}");
            _log.Log($"Node {lid} → HEARTBEAT TIMEOUT");
            _peerView[lid] = NodeStatus.Failed;
            _log.Log($"Node {lid} → FAILED");

            await StartElectionAsync(observedTerm, ct);
            return false;
        }
    }

    /// <summary>Фоновый цикл проверки лидера.</summary>
    public async Task RunHeartbeatLoopAsync(TimeSpan interval, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await CheckLeaderAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.Log($"Node {Id} → ошибка heartbeat-цикла: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException) { /* остановка приложения */ }
    }

    // ───────────────────────── выбор лидера ─────────────────────────

    public Task StartElectionAsync(CancellationToken ct = default) => StartElectionAsync(Term, ct);

    /// <param name="observedTerm">
    /// term, который инициатор видел, когда заметил проблему. Если пока мы ждали своей очереди,
    /// кто-то уже провёл выборы (term вырос), повторные выборы не нужны.
    /// </param>
    internal async Task StartElectionAsync(int observedTerm, CancellationToken ct)
    {
        if (Status == NodeStatus.Failed) return;

        await _electionGate.WaitAsync(ct);
        try
        {
            lock (_sync)
            {
                if (Status == NodeStatus.Failed || Term > observedTerm)
                    return;
            }

            _log.Log($"Election started (инициатор Node {Id})");

            var probes = await ProbePeersAsync(ct);

            foreach (var p in probes.OrderBy(x => x.Id))
            {
                if (p.Alive)
                {
                    _log.Log($"Node {p.Id} AVAILABLE");
                }
                else
                {
                    _log.Log($"Node {p.Id} → NO RESPONSE");
                    _log.Log($"Node {p.Id} excluded");
                }
            }

            var available = probes.Where(x => x.Alive).Select(x => x.Id).ToList();
            int winner = available.Max();                                  // правило: максимальный ID
            int newTerm = Math.Max(probes.Max(x => x.Term), observedTerm) + 1;
            long maxVersion = probes.Where(x => x.Alive).Max(x => x.Version);

            _log.Log($"Node {winner} elected as LEADER (term {newTerm}, доступно {available.Count}/{_allIds.Count})");

            var announce = new NodeMessage(
                ClusterMessageType.Coordinator, Id, newTerm,
                LeaderId: winner, Version: maxVersion);

            await Task.WhenAll(available.Select(id => SendSafeAsync(id, announce, ct)));
        }
        finally
        {
            _electionGate.Release();
        }
    }

    private sealed record Probe(int Id, bool Alive, int Term, long Version);

    private async Task<List<Probe>> ProbePeersAsync(CancellationToken ct)
    {
        var heartbeat = new NodeMessage(ClusterMessageType.Heartbeat, Id);

        var tasks = _allIds.Select(async id =>
        {
            if (id == Id)
            {
                var self = GetInfo();
                return new Probe(id, true, self.Term, self.CommittedVersion);
            }

            try
            {
                var r = await _transport.SendAsync(Id, id, heartbeat, ct);
                bool alive = r.Type == ClusterMessageType.Alive;
                _peerView[id] = alive ? NodeStatus.Available : NodeStatus.Failed;
                return new Probe(id, alive, r.Term, r.Version);
            }
            catch (NodeUnavailableException)
            {
                _peerView[id] = NodeStatus.Failed;
                return new Probe(id, false, 0, 0);
            }
        });

        return (await Task.WhenAll(tasks)).ToList();
    }

    private async Task SendSafeAsync(int targetId, NodeMessage message, CancellationToken ct)
    {
        try
        {
            if (targetId == Id)
                await HandleAsync(message);
            else
                await _transport.SendAsync(Id, targetId, message, ct);
        }
        catch (NodeUnavailableException ex)
        {
            _log.Log($"Node {Id} → не удалось связаться с Node {targetId}: {ex.Message}");
        }
    }

    // ───────────────────────── предложение и голосование ─────────────────────────

    private sealed record VoteResult(int Id, VoteKind Kind, string? Info);

    /// <summary>Лидер предлагает значение, собирает голоса и считает большинство.</summary>
    public async Task<ProposalResult> ProposeAsync(
        string operation, string payload, CancellationToken ct = default)
    {
        int total = _allIds.Count;

        if (string.IsNullOrWhiteSpace(operation))
            return ProposalResult.Failure(Id, total, "пустая операция");

        await _proposeLock.WaitAsync(ct);
        try
        {
            bool canPropose;
            int term;
            long version;
            lock (_sync)
            {
                canPropose = Status == NodeStatus.Available && Role == NodeRole.Leader;
                term = Term;
                version = CommittedVersion + 1;
            }

            if (!canPropose)
            {
                _log.Log($"Node {Id} → не может предлагать значение: не является доступным лидером");
                return ProposalResult.Failure(Id, total, "узел не является доступным лидером");
            }

            var proposal = new Proposal(version, operation, payload);
            _log.Log($"Leader Node {Id} → PROPOSE Version={version} ({operation}: {payload})");

            var votes = (await Task.WhenAll(_allIds.Select(id => CollectVoteAsync(id, term, proposal, ct))))
                .OrderBy(v => v.Id)
                .ToList();

            foreach (var v in votes)
            {
                _log.Log(v.Kind switch
                {
                    VoteKind.Yes => $"Node {v.Id} → YES",
                    VoteKind.No  => $"Node {v.Id} → NO ({v.Info})",
                    _            => $"Node {v.Id} → NO RESPONSE"
                });
            }

            int yes = votes.Count(v => v.Kind == VoteKind.Yes);
            int no = votes.Count(v => v.Kind == VoteKind.No);
            int none = votes.Count(v => v.Kind == VoteKind.NoResponse);
            int majority = total / 2 + 1;           // от ОБЩЕГО числа узлов, а не от доступных

            _log.Log($"YES = {yes}");
            _log.Log($"NO = {no}, NO RESPONSE = {none}");
            _log.Log($"Majority = {majority}");

            bool achieved = yes >= majority;
            string reason;

            if (achieved)
            {
                _log.Log("CONSENSUS ACHIEVED");
                reason = "CONSENSUS ACHIEVED";

                var commit = new NodeMessage(ClusterMessageType.Commit, Id, term, proposal);
                await Task.WhenAll(votes
                    .Where(v => v.Kind == VoteKind.Yes)
                    .Select(v => SendSafeAsync(v.Id, commit, ct)));
            }
            else
            {
                reason = $"CONSENSUS NOT ACHIEVED: YES = {yes}, необходимо {majority} из {total}";
                _log.Log(reason);
            }

            return new ProposalResult(achieved, version, Id, yes, no, none, majority, total, reason);
        }
        finally
        {
            _proposeLock.Release();
        }
    }

    private async Task<VoteResult> CollectVoteAsync(int id, int term, Proposal proposal, CancellationToken ct)
    {
        var msg = new NodeMessage(ClusterMessageType.Propose, Id, term, proposal);

        try
        {
            var resp = id == Id
                ? await HandleAsync(msg)
                : await _transport.SendAsync(Id, id, msg, ct);

            if (resp.Type == ClusterMessageType.Vote && resp.VoteYes is bool yes)
                return new VoteResult(id, yes ? VoteKind.Yes : VoteKind.No, resp.Info);

            // ошибочный ответ не считается голосом
            return new VoteResult(id, VoteKind.NoResponse, $"ошибочный ответ: {resp.Type}");
        }
        catch (NodeUnavailableException)
        {
            return new VoteResult(id, VoteKind.NoResponse, "нет ответа");
        }
    }
}
