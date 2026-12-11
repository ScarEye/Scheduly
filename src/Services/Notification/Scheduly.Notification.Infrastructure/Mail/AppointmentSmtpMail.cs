using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Notification.Application;

namespace Scheduly.Notification.Infrastructure.Mail;

public sealed class AppointmentSmtpMail(IOutboundMail mail) : IAppointmentMailSender
{
    public Task SendAsync(RenderedMail message, CancellationToken cancellationToken) =>
        mail.SendAsync(message.To, message.Subject, message.Text, message.Html, cancellationToken);
}
