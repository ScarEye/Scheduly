using Scheduly.Appointment.Application;
using Scheduly.Appointment.Infrastructure;
using Scheduly.BuildingBlocks.Web;

MigrateCommand.Configure(args);
var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);
builder.AddSchedulyRabbitHealth();
builder.Services.AddAppointmentApplication();
builder.Services.AddAppointmentInfrastructure(builder.Configuration);
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AppointmentBlocksRead", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "appointment.blocks.read");
    });
    options.AddPolicy("AppointmentGuest", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "appointment.guest");
    });
});

var app = builder.Build();
await AppointmentInfrastructure.PrepareAppointmentAsync(app.Services);
if (MigrateCommand.Requested(args))
{
    return;
}

app.UseSchedulyDefaults(mapControllers: false);
app.UseAuthentication();
app.UseAuthorization();
app.UseQueryTenant();
app.MapControllers();
app.Run();

public partial class Program;
