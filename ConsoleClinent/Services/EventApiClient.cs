using System.Net.Http.Json;
using Server.Application.DTO;

namespace ConsoleClinet.Services;

public class EventApiClient : IEventApiClient
{
    private readonly HttpClient _httpClient;
    
    public EventApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }
    
    public async Task<string> CreateEventAsync(CreateEventCommand command)
    {
        var response = await _httpClient.PostAsJsonAsync("api/events", command);
        return await ProcessResponseAsync(response);
    }

    public async Task<string> RegisterParticipantAsync(RegisterParticipantCommand command)
    {
        var response = await _httpClient.PostAsJsonAsync("api/registrations", command);
        return await ProcessResponseAsync(response);
    }

    public async Task<string> CancelRegistrationAsync(Guid registrationId)
    {
        var response = await _httpClient.PostAsync($"api/registrations/{registrationId}/cancel", null);
        return await ProcessResponseAsync(response);
    }

    public async Task<string> IssueTicketAsync(IssueTicketCommand command)
    {
        var response = await _httpClient.PostAsJsonAsync("api/tickets/issue", command);
        return await ProcessResponseAsync(response);
    }

    public Task<string> ClusterCommandAsync(string command)
    {
        throw new NotImplementedException(); 
    }

    public Task<string> SendCustomRequestAsync(string action, object payload)
    {
        throw new NotImplementedException();
    }

    private static async Task<string> ProcessResponseAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var errorMessage = string.IsNullOrWhiteSpace(content) 
                ? "Сервер не вернул деталей ошибки." 
                : content;
                
            throw new HttpRequestException($"[{(int)response.StatusCode} {response.StatusCode}] {errorMessage}");
        }

        return string.IsNullOrWhiteSpace(content) ? "Операция успешно выполнена." : content;
    }
}