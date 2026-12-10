using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Scheduly.Identity.Application.Accounts;

namespace Scheduly.Identity.Infrastructure.Mail;

public sealed class SmtpAccountMail(IConfiguration configuration) : IAccountMail
{
    public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
    {
        var body = $"Confirm your Scheduly email with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return SendAsync(email, "Verify your Scheduly email", body, cancellationToken);
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken)
    {
        var body = $"Reset your Scheduly password with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return SendAsync(email, "Reset your Scheduly password", body, cancellationToken);
    }

    public Task SendInvitationAsync(string email, string displayName, string token, CancellationToken cancellationToken)
    {
        var body = $"Hello {displayName},{Environment.NewLine}Accept your Scheduly invitation with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return SendAsync(email, "Accept your Scheduly invitation", body, cancellationToken);
    }

    private async Task SendAsync(string email, string subject, string body, CancellationToken cancellationToken)
    {
        var host = configuration["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Smtp:Host is required.");
        }

        var port = int.TryParse(configuration["Smtp:Port"], out var parsed) ? parsed : 1025;
        var from = configuration["Smtp:From"];
        if (string.IsNullOrWhiteSpace(from))
        {
            from = "scheduly@localhost";
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, SecureSocketOptions.None, cancellationToken);
        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
