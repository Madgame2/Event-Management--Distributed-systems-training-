using ConsoleClinet.Services;
using ConsoleClinet.UI;
using Server.Application.DTO;

namespace Client.UI;

public class EventConsoleMenu
{
    private readonly IEventApiClient _apiClient;

    public EventConsoleMenu(IEventApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public async Task RunAsync()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        while (true)
        {
            Console.Clear();
            ConsoleRenderer.DrawHeader();
            ConsoleRenderer.DrawMenu();

            var choice = ConsoleRenderer.ReadInput("Выберите действие");

            if (choice == "0")
            {
                ConsoleRenderer.PrintInfo("Завершение сеанса...");
                break;
            }

            try
            {
                switch (choice)
                {
                    case "1":
                        await HandleCreateEventAsync();
                        break;
                    case "2":
                        await HandleRegisterParticipantAsync();
                        break;
                    case "3":
                        await HandleCancelRegistrationAsync();
                        break;
                    case "4":
                        await HandleIssueTicketAsync();
                        break;
                    case "5":
                        await HandleClusterAsync();
                        break;
                    default:
                        ConsoleRenderer.PrintError("Неизвестный пункт меню. Попробуйте снова.");
                        break;
                }
            }
            catch (Exception ex)
            {
                ConsoleRenderer.PrintError(ex.Message);
            }

            ConsoleRenderer.PrintInfo("\nНажмите любую клавишу для продолжения...");
            Console.ReadKey();
        }
    }
    private async Task HandleClusterAsync()
    {
        ConsoleRenderer.PrintSectionHeader("Управление кластером");
        Console.WriteLine("1 - статус | 2 - отказ узла | 3 - восстановить узел | 4 - предложить значение");
        Console.WriteLine("5 - эксперимент (1-4) | 6 - журнал | 7 - сброс | 0 - назад");

        string? command = ConsoleRenderer.ReadInput("Действие") switch
        {
            "1" => "status",
            "2" => AskNumber("ID узла для отказа (1-5)", "fail"),
            "3" => AskNumber("ID узла для восстановления (1-5)", "recover"),
            "4" => $"propose ClientChange {ConsoleRenderer.ReadInput("Значение (например, RegistrationStatus=Confirmed)")}",
            "5" => AskNumber("Номер эксперимента (1-4)", "experiment"),
            "6" => "log 40",
            "7" => "reset",
            _ => null
        };

        if (command is null) return;

        ConsoleRenderer.PrintInfo("Отправка команды кластеру...");
        var output = await _apiClient.ClusterCommandAsync(command);
        Console.WriteLine(output);
    }
    private static string? AskNumber(string prompt, string command)
    {
        if (int.TryParse(ConsoleRenderer.ReadInput(prompt), out var n))
            return $"{command} {n}";

        ConsoleRenderer.PrintError("Нужно ввести число.");
        return null;
    }
    
    private async Task HandleCreateEventAsync()
    {
        ConsoleRenderer.PrintSectionHeader("Создание мероприятия");

        var title = ConsoleRenderer.ReadInput("Название мероприятия");
        
        if (!int.TryParse(ConsoleRenderer.ReadInput("Через сколько дней начало"), out int days))
        {
            ConsoleRenderer.PrintError("Количество дней должно быть числом.");
            return;
        }

        if (!int.TryParse(ConsoleRenderer.ReadInput("Максимальная вместимость"), out int capacity))
        {
            ConsoleRenderer.PrintError("Вместимость должна быть числом.");
            return;
        }

        var command = new CreateEventCommand(
            Title: title,
            StartDate: DateTime.UtcNow.AddDays(days),
            VenueId: Guid.NewGuid(),
            MaxCapacity: capacity
        );

        ConsoleRenderer.PrintInfo("Формирование и отправка запроса на сервер...");
        var result = await _apiClient.CreateEventAsync(command);
        ConsoleRenderer.PrintSuccess(result);
    }

    private async Task HandleRegisterParticipantAsync()
    {
        ConsoleRenderer.PrintSectionHeader("Регистрация участника");

        var rawEventId = ConsoleRenderer.ReadInput("ID мероприятия (GUID)");
        if (!Guid.TryParse(rawEventId, out var eventId))
        {
            ConsoleRenderer.PrintError("Неверный формат GUID для ID мероприятия.");
            return;
        }

        var rawParticipantId = ConsoleRenderer.ReadInput("ID участника (GUID)");
        if (!Guid.TryParse(rawParticipantId, out var participantId))
        {
            ConsoleRenderer.PrintError("Неверный формат GUID для ID участника.");
            return;
        }

        var command = new RegisterParticipantCommand(
            EventId: eventId,
            ParticipantId: participantId
        );

        ConsoleRenderer.PrintInfo("Формирование и отправка запроса на сервер...");
        var result = await _apiClient.RegisterParticipantAsync(command);
        ConsoleRenderer.PrintSuccess(result);
    }

    private async Task HandleCancelRegistrationAsync()
    {
        ConsoleRenderer.PrintSectionHeader("Отмена регистрации");

        var rawRegistrationId = ConsoleRenderer.ReadInput("ID регистрации (GUID)");
        if (!Guid.TryParse(rawRegistrationId, out var registrationId))
        {
            ConsoleRenderer.PrintError("Неверный формат GUID для ID регистрации.");
            return;
        }

        ConsoleRenderer.PrintInfo("Формирование и отправка запроса на отмену...");
        var result = await _apiClient.CancelRegistrationAsync(registrationId);
        ConsoleRenderer.PrintSuccess(result);
    }

    private async Task HandleIssueTicketAsync()
    {
        ConsoleRenderer.PrintSectionHeader("Выпуск билета");

        var rawRegistrationId = ConsoleRenderer.ReadInput("ID регистрации (GUID)");
        if (!Guid.TryParse(rawRegistrationId, out var registrationId))
        {
            ConsoleRenderer.PrintError("Неверный формат GUID для ID регистрации.");
            return;
        }

        var command = new IssueTicketCommand(RegistrationId: registrationId);

        ConsoleRenderer.PrintInfo("Формирование и отправка запроса на билет...");
        var result = await _apiClient.IssueTicketAsync(command);
        ConsoleRenderer.PrintSuccess(result);
    }
}