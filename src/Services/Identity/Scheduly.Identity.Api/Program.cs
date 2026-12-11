using Scheduly.BuildingBlocks.Web;
using Scheduly.Identity.Application;
using Scheduly.Identity.Infrastructure;

MigrateCommand.Configure(args);
var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);
builder.Services.AddIdentityApplication();
builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("IdentityMembershipBind", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "identity.memberships.bind");
    });
    options.AddPolicy("IdentityInvitationSend", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "identity.invitations.send");
    });
});

var app = builder.Build();
await app.PrepareIdentityAsync();
if (MigrateCommand.Requested(args))
{
    return;
}

app.UseSchedulyDefaults(mapControllers: false);
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program;
