using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Application.Cluster;

/// <summary>
/// "Сеть" между узлами. Позже можно написать WebSocketTransport / TcpTransport
/// с тем же интерфейсом, логика узлов при этом не изменится.
/// </summary>
public interface INodeTransport
{
    /// <summary>
    /// Отправляет сообщение и ждёт ответ.
    /// Бросает NodeUnavailableException, если узел не ответил.
    /// </summary>
    Task<NodeMessage> SendAsync(int fromId, int toId, NodeMessage message, CancellationToken ct = default);
}

public sealed class InMemoryTransport : INodeTransport
{
    private readonly ConcurrentDictionary<int, ClusterNode> _nodes = new();
    private readonly TimeSpan _timeout;

    public InMemoryTransport(TimeSpan responseTimeout)
    {
        _timeout = responseTimeout;
    }

    public void Register(ClusterNode node) => _nodes[node.Id] = node;

    public async Task<NodeMessage> SendAsync(
        int fromId, int toId, NodeMessage message, CancellationToken ct = default)
    {
        if (!_nodes.TryGetValue(toId, out var target))
            throw new NodeUnavailableException(toId, "узел не зарегистрирован");

        if (_nodes.TryGetValue(fromId, out var sender) && sender.Status == NodeStatus.Failed)
            throw new NodeUnavailableException(fromId, "отправитель в состоянии FAILED");

        if (target.Status == NodeStatus.Failed)
        {
            await Task.Delay(_timeout, ct);
            throw new NodeUnavailableException(toId, "нет ответа (таймаут)");
        }

        try
        {
            return await target.HandleAsync(message).WaitAsync(_timeout, ct);
        }
        catch (TimeoutException)
        {
            throw new NodeUnavailableException(toId, "нет ответа (таймаут)");
        }
    }
}
