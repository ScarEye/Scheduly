using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Internal;
using Scheduly.Identity.Application.Invitations;
using Scheduly.Identity.Application.Passwords;
using Scheduly.Identity.Application.Registration;
using Scheduly.Identity.Application.Sessions;
using Scheduly.Identity.Application.Validation;

namespace Scheduly.Identity.Api;

[ApiController]
[Route("api/identity")]
public sealed class IdentityController(
    RegisterOwner registerOwner,
    VerifyEmail verifyEmail,
    Login login,
    RefreshSession refreshSession,
    Logout logout,
    SwitchMembership switchMembership,
    ForgotPassword forgotPassword,
    ResetPassword resetPassword,
    AcceptInvitation acceptInvitation) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterOwnerCommand command, CancellationToken cancellationToken)
    {
        var result = await registerOwner.ExecuteAsync(command, ApiResults.ClientKey(HttpContext), cancellationToken);
        return ApiResults.From(this, result, Accepted(new { message = RegisterOwner.GenericMessage }));
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> Verify([FromBody] VerifyEmailCommand command, CancellationToken cancellationToken)
    {
        var result = await verifyEmail.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginCommand command, CancellationToken cancellationToken)
    {
        var result = await login.ExecuteAsync(command, ApiResults.ClientKey(HttpContext), cancellationToken);
        return ApiResults.From(this, result, session => Session(session));
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] TokenRequest? request, CancellationToken cancellationToken)
    {
        var refreshToken = RefreshToken(request?.RefreshToken);
        if (refreshToken is null)
        {
            RefreshCookies.Clear(HttpContext);
            return Unauthorized();
        }

        var result = await refreshSession.ExecuteAsync(refreshToken, cancellationToken);
        if (!result.IsSuccess)
        {
            RefreshCookies.Clear(HttpContext);
        }

        return ApiResults.From(this, result, session => Session(session));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] TokenRequest? request, CancellationToken cancellationToken)
    {
        var result = await logout.ExecuteAsync(RefreshToken(request?.RefreshToken), cancellationToken);
        RefreshCookies.Clear(HttpContext);
        return ApiResults.From(this, result, NoContent());
    }

    [Authorize]
    [HttpPost("switch-membership")]
    public async Task<IActionResult> Switch([FromBody] SwitchRequest? request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var userId))
        {
            return Unauthorized();
        }

        var refreshToken = RefreshToken(request?.RefreshToken);
        if (refreshToken is null)
        {
            return Unauthorized();
        }

        var result = await switchMembership.ExecuteAsync(
            new SwitchMembershipCommand(userId, refreshToken, request?.MembershipId),
            cancellationToken);
        return ApiResults.From(this, result, session => Session(session));
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> Forgot([FromBody] EmailRequest request, CancellationToken cancellationToken)
    {
        var result = await forgotPassword.ExecuteAsync(request.Email, ApiResults.ClientKey(HttpContext), cancellationToken);
        return ApiResults.From(this, result, Accepted(new { message = ForgotPassword.GenericMessage }));
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> Reset([FromBody] ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var result = await resetPassword.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    [HttpPost("accept-invite")]
    public async Task<IActionResult> AcceptInvite([FromBody] AcceptInvitationCommand command, CancellationToken cancellationToken)
    {
        var result = await acceptInvitation.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    public sealed record TokenRequest(string? RefreshToken);

    public sealed record SwitchRequest(string? RefreshToken, Guid? MembershipId);

    public sealed record EmailRequest(string Email);

    public sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn, string TokenType)
    {
        public static TokenResponse From(AuthSession session) => new(session.AccessToken, session.RefreshToken, session.ExpiresIn, "Bearer");
    }

    private IActionResult Session(AuthSession session)
    {
        RefreshCookies.Write(HttpContext, session.RefreshToken);
        return Ok(TokenResponse.From(session));
    }

    private string? RefreshToken(string? bodyToken) =>
        string.IsNullOrWhiteSpace(bodyToken) ? RefreshCookies.Read(HttpContext) : bodyToken.Trim();
}

[ApiController]
[Route("internal")]
public sealed class InternalIdentityController(
    IssueInternalToken issueInternalToken,
    BindMembership bindMembership,
    InviteEmployee inviteEmployee) : ControllerBase
{
    [HttpPost("tokens")]
    public IActionResult CreateToken([FromBody] IssueInternalTokenCommand command)
    {
        var result = issueInternalToken.Execute(command);
        return ApiResults.From(this, result, session => Ok(new { accessToken = session.AccessToken, expiresIn = session.ExpiresIn, tokenType = "Bearer" }));
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "IdentityMembershipBind")]
    [HttpPost("memberships")]
    public async Task<IActionResult> Bind([FromBody] BindMembershipCommand command, CancellationToken cancellationToken)
    {
        var result = await bindMembership.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, NoContent());
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme, Policy = "IdentityInvitationSend")]
    [HttpPost("invitations")]
    public async Task<IActionResult> Invite([FromBody] InviteEmployeeCommand command, CancellationToken cancellationToken)
    {
        var result = await inviteEmployee.ExecuteAsync(command, cancellationToken);
        return ApiResults.From(this, result, userId => Ok(new { userId }));
    }

    [Authorize(AuthenticationSchemes = SchedulyAuthentication.InternalScheme)]
    [HttpGet("probe")]
    public IActionResult Probe() => Ok(new { status = "ok" });
}
