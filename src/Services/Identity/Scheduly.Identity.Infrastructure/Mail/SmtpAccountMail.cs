using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Identity.Application.Accounts;

namespace Scheduly.Identity.Infrastructure.Mail;

public sealed class SmtpAccountMail(IOutboundMail mail) : IAccountMail
{
    public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken)
    {
        var body = $"Confirm your Scheduly email with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return mail.SendAsync(email, "Verify your Scheduly email", body, null, cancellationToken);
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken)
    {
        var body = $"Reset your Scheduly password with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return mail.SendAsync(email, "Reset your Scheduly password", body, null, cancellationToken);
    }

    public Task SendInvitationAsync(string email, string displayName, string token, CancellationToken cancellationToken)
    {
        var body = $"Hello {displayName},{Environment.NewLine}Accept your Scheduly invitation with this single-use token:{Environment.NewLine}token: {token}{Environment.NewLine}";
        return mail.SendAsync(email, "Accept your Scheduly invitation", body, null, cancellationToken);
    }
}
