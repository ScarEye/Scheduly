using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Internal;
using Scheduly.Identity.Application.Invitations;
using Scheduly.Identity.Application.Passwords;
using Scheduly.Identity.Application.Registration;
using Scheduly.Identity.Application.Sessions;

namespace Scheduly.Identity.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RegisterOwner>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<SessionIssuer>();
        services.AddScoped<RegisterOwner>();
        services.AddScoped<VerifyEmail>();
        services.AddScoped<Login>();
        services.AddScoped<RefreshSession>();
        services.AddScoped<Logout>();
        services.AddScoped<SwitchMembership>();
        services.AddScoped<ForgotPassword>();
        services.AddScoped<ResetPassword>();
        services.AddScoped<IssueInternalToken>();
        services.AddScoped<BindMembership>();
        services.AddScoped<InviteEmployee>();
        services.AddScoped<AcceptInvitation>();
        return services;
    }
}
