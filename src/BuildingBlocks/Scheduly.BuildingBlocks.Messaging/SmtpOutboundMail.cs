using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Scheduly.BuildingBlocks.Messaging;

public interface IOutboundMail
{
    Task SendAsync(string to, string subject, string textBody, string? htmlBody, CancellationToken cancellationToken);
}

public sealed class SmtpOutboundMail(IConfiguration configuration) : IOutboundMail
{
    public async Task SendAsync(string to, string subject, string textBody, string? htmlBody, CancellationToken cancellationToken)
    {
        var host = configuration["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("SMTP send failed.");
        }

        var port = int.TryParse(configuration["Smtp:Port"], out var parsed) ? parsed : 1025;
        var from = configuration["Smtp:From"];
        if (string.IsNullOrWhiteSpace(from))
        {
            from = "scheduly@localhost";
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        var body = new BodyBuilder { TextBody = textBody };
        if (!string.IsNullOrWhiteSpace(htmlBody))
        {
            body.HtmlBody = htmlBody;
        }

        message.Body = body.ToMessageBody();

        var user = configuration["Smtp:User"];
        var password = configuration["Smtp:Password"];
        var socket = port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.None,
        };

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(host, port, socket, cancellationToken);
            if (!string.IsNullOrWhiteSpace(user))
            {
                await client.AuthenticateAsync(user, password ?? string.Empty, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new InvalidOperationException("SMTP send failed.");
        }
    }
}
