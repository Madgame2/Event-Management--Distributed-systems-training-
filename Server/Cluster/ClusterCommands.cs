using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Application.Cluster;

/// <summary>
/// Текстовые команды управления кластером. Вызываются из вашего WebSocket-обработчика:
///   var text = await _commands.ExecuteAsync("fail 5");
/// и результат отправляется клиенту.
/// </summary>
public sealed class ClusterCommands
{
    private readonly ClusterManager _cluster;

    public ClusterCommands(ClusterManager cluster)
    {
        _cluster = cluster;
    }

    public const string Help =
        "Команды кластера:\n" +
        "  status                       - состояние узлов, лидер, большинство\n" +
        "  fail <id>                    - смоделировать отказ узла\n" +
        "  recover <id>                 - вернуть узел в строй\n" +
        "  elect                        - запустить выборы лидера\n" +
        "  reject <id> on|off           - узел голосует NO на любые предложения\n" +
        "  propose <операция> <данные>  - предложить значение и провести голосование\n" +
        "  experiment <1-4>             - эксперимент из ЛР (1: все узлы, 2: -1 узел, 3: -2, 4: -3)\n" +
        "  reset                        - вернуть все узлы в строй и выбрать лидера\n" +
        "  log [N]                      - последние N строк журнала";

    public async Task<string> ExecuteAsync(string? commandLine, CancellationToken ct = default)
    {
        var parts = (commandLine ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
            return Help;

        try
        {
            switch (parts[0].ToLowerInvariant())
            {
                case "status":
                    return _cluster.GetStatusText();

                case "fail":
                {
                    int id = ParseId(parts);
                    _cluster.FailNode(id);
                    return $"Node {id} → FAILED\n{_cluster.GetStatusText()}";
                }

                case "recover":
                {
                    int id = ParseId(parts);
                    await _cluster.RecoverNodeAsync(id, ct);
                    return $"Node {id} восстановлен\n{_cluster.GetStatusText()}";
                }

                case "elect":
                    await _cluster.ElectAsync(ct);
                    return _cluster.GetStatusText();

                case "reject":
                {
                    int id = ParseId(parts);
                    bool on = parts.Length >= 3 && parts[2].Equals("on", StringComparison.OrdinalIgnoreCase);
                    _cluster.SetRejecting(id, on);
                    return $"Node {id}: голосование {(on ? "всегда NO" : "в обычном режиме")}";
                }

                case "propose":
                {
                    if (parts.Length < 2)
                        throw new ArgumentException("Пример: propose IssueTicket RegistrationStatus=TicketIssued");

                    var result = await _cluster.ProposeAsync(
                        parts[1], string.Join(' ', parts.Skip(2)), ct);
                    return FormatResult(result);
                }

                case "experiment":
                    return await RunExperimentAsync(ParseNumber(parts, "Номер эксперимента 1-4"), ct);

                case "reset":
                    await _cluster.ResetAsync(ct);
                    return _cluster.GetStatusText();

                case "log":
                {
                    int n = parts.Length >= 2 && int.TryParse(parts[1], out var parsed) ? parsed : 30;
                    return string.Join('\n', _cluster.Log.Last(n));
                }

                default:
                    return $"Неизвестная команда: {parts[0]}\n{Help}";
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return $"Ошибка: {ex.Message}";
        }
    }

    private async Task<string> RunExperimentAsync(int number, CancellationToken ct)
    {
        int[] failed = number switch
        {
            1 => Array.Empty<int>(),
            2 => new[] { 5 },
            3 => new[] { 4, 5 },
            4 => new[] { 3, 4, 5 },
            _ => throw new ArgumentException("Номер эксперимента должен быть от 1 до 4")
        };

        _cluster.Log.Log($"===== ЭКСПЕРИМЕНТ {number}: отказ узлов [{string.Join(", ", failed)}] =====");
        await _cluster.ResetAsync(ct);

        foreach (var id in failed)
            _cluster.FailNode(id);

        var result = await _cluster.ProposeAsync(
            "Experiment", $"RegistrationStatus=Confirmed (эксперимент {number})", ct);

        return $"Эксперимент {number}: доступно {_cluster.AvailableCount}/{_cluster.Nodes.Count}\n" +
               FormatResult(result) + "\n" + _cluster.GetStatusText();
    }

    public static string FormatResult(ProposalResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine(r.Achieved ? "CONSENSUS ACHIEVED" : "CONSENSUS NOT ACHIEVED");
        sb.AppendLine($"Лидер: {(r.LeaderId > 0 ? $"Node {r.LeaderId}" : "нет")}, версия: {r.Version}");
        sb.Append($"YES = {r.YesVotes}, NO = {r.NoVotes}, NO RESPONSE = {r.NoResponse}, " +
                  $"Majority = {r.Majority} из {r.TotalNodes}");
        if (!r.Achieved)
            sb.Append($"\nПричина: {r.Reason}");
        return sb.ToString();
    }

    private static int ParseId(string[] parts) =>
        ParseNumber(parts, "Укажите ID узла, например: fail 5");

    private static int ParseNumber(string[] parts, string error)
    {
        if (parts.Length < 2 || !int.TryParse(parts[1], out var value))
            throw new ArgumentException(error);
        return value;
    }
}
