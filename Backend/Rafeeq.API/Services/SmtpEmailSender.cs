using System.Net;
using System.Net.Mail;

namespace Rafeeq.API.Services;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSenderService
{
    public async Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken = default)
    {
        var section = configuration.GetSection("Email:Smtp");
        var host = section["Host"];
        var from = section["From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("SMTP is not configured. Set Email__Smtp__Host and Email__Smtp__From.");

        using var message = new MailMessage(from, email, subject, body) { IsBodyHtml = false };
        using var client = new SmtpClient(host, section.GetValue<int?>("Port") ?? 587)
        {
            EnableSsl = section.GetValue("EnableSsl", true)
        };
        var username = section["Username"];
        var password = section["Password"];
        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, password);
        await client.SendMailAsync(message, cancellationToken);
    }
}
