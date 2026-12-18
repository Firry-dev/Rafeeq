namespace Rafeeq.API.Services;

public sealed class DevelopmentEmailSender(DevelopmentEmailVault vault) : IEmailSenderService
{
    public Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken = default) =>
        vault.StoreAsync(email, subject, body, cancellationToken);
}
