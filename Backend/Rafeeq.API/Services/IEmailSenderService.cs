namespace Rafeeq.API.Services;

public interface IEmailSenderService
{
    Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken = default);
}
