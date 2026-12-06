using Server.Application.DTO;

namespace ConsoleClinet.Services;

public interface IEventApiClient
{
    Task<string> CreateEventAsync(CreateEventCommand command);
    Task<string> RegisterParticipantAsync(RegisterParticipantCommand command);
    Task<string> CancelRegistrationAsync(Guid registrationId);
    Task<string> IssueTicketAsync(IssueTicketCommand command);
    Task<string> ClusterCommandAsync(string command);
    
    Task<string> SendCustomRequestAsync(string action, object payload);
}