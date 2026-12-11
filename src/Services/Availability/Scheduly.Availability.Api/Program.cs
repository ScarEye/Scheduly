using Scheduly.Availability.Application;
using Scheduly.Availability.Infrastructure;
using Scheduly.BuildingBlocks.Web;

MigrateCommand.Configure(args);
var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);
builder.AddSchedulyRabbitHealth();
builder.Services.AddAvailabilityApplication();
builder.Services.AddAvailabilityInfrastructure(builder.Configuration);
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AvailabilityRead", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "availability.slots.read");
    });
});

var app = builder.Build();
if (MigrateCommand.Requested(args) || !app.Environment.IsEnvironment("Testing"))
{
    await AvailabilityInfrastructure.PrepareAvailabilityAsync(app.Services);
}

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
