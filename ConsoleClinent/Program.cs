using Client.UI;
using ConsoleClinet.Services;

var wsUri = new Uri("ws://localhost:8080/ws");

await using var apiClient = new EventWebSocketClient(wsUri);

 
var timeService = new TimeSyncService(); 
timeService.SimulatedClockSkew = TimeSpan.FromMinutes(5);

Console.WriteLine("=== ЭКСПЕРИМЕНТ: СИНХРОНИЗАЦИЯ ВРЕМЕНИ ===");
Console.WriteLine($"[Имитация] Рассинхрон часов клиента: {timeService.SimulatedClockSkew.TotalMinutes} мин.\n");

Console.WriteLine("--- 1. ДО СИНХРОНИЗАЦИИ ---");
DateTime uncorrectedTime = timeService.RawClientTime;
Console.WriteLine($"Нескорректированное время клиента: {uncorrectedTime:HH:mm:ss.fff}");

DateTime eventStartUncorrected = uncorrectedTime.AddMinutes(1);
Console.WriteLine($"Запрос создания события на время: {eventStartUncorrected:HH:mm:ss.fff}");
Console.WriteLine("⚠️ ПРОБЛЕМА: Так как часы клиента спешат на 5 минут, для сервера эта дата окажется в прошлом или вызовет ошибочный расчёт временных интервалов!\n");

Console.WriteLine("--- 2. ВЫПОЛНЕНИЕ СИНХРОНИЗАЦИИ ВРЕМЕНИ ---");
Console.WriteLine("Запрос времени сервера...");

await timeService.SynchronizeAsync(async (action, payload) => 
{
    // Вызов вашего существующего WebSocket клиента
    return await apiClient.SendCustomRequestAsync(action, payload); 
});

Console.WriteLine($"[Результат] Сетевая задержка (RTT): {timeService.LastRtt.TotalMilliseconds} мс");
Console.WriteLine($"[Результат] Рассчитанная поправка (Offset): {timeService.CalculatedOffset.TotalMilliseconds} мс\n");

Console.WriteLine("--- 3. ПОСЛЕ СИНХРОНИЗАЦИИ ---");
DateTime correctedTime = timeService.SyncedClientTime;
Console.WriteLine($"Синхронизированное время клиента:  {correctedTime:HH:mm:ss.fff}");

DateTime eventStartCorrected = correctedTime.AddMinutes(1);
Console.WriteLine($"Запрос создания события на время:  {eventStartCorrected:HH:mm:ss.fff}");

Console.WriteLine("\n=== СРАВНЕНИЕ ВРЕМЕННЫХ МЕТОК ===");
Console.WriteLine($"{"Параметр",-30} | {"До синхронизации",-20} | {"После синхронизации",-20}");
Console.WriteLine(new string('-', 78));
Console.WriteLine($"{"Время клиента",-30} | {uncorrectedTime,-20:HH:mm:ss.fff} | {correctedTime,-20:HH:mm:ss.fff}");
Console.WriteLine($"{"Ошибка относительно сервера",-30} | {"+05:00.000 (ошибка)",-20} | {"~00:00.000 (точно)",-20}");

Console.ReadKey();

var menu = new EventConsoleMenu(apiClient);

await menu.RunAsync();