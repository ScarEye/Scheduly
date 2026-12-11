using Scheduly.BuildingBlocks.Web;
using Scheduly.Notification.Application;
using Scheduly.Notification.Infrastructure;
using Scheduly.Notification.Infrastructure.Messaging;

MigrateCommand.Configure(args);
var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);
builder.AddSchedulyRabbitHealth();
builder.Services.AddNotificationApplication();
builder.Services.AddNotificationInfrastructure(builder.Configuration);
builder.Services.AddSchedulyAuthentication(builder.Configuration);

var app = builder.Build();
await NotificationInfrastructure.PrepareNotificationAsync(app.Services);
if (MigrateCommand.Requested(args))
{
    return;
}

app.UseSchedulyDefaults(mapControllers: false);
app.UseAuthentication();
app.UseAuthorization();
app.UseQueryTenant();
app.MapControllers();
if (!app.Environment.IsProduction())
{
    app.MapPost("/api/notifications/dead-letters/replay", async (DeadLetterReplay replay, CancellationToken cancellationToken) =>
    {
        var replayed = await replay.ExecuteAsync(cancellationToken);
        return Results.Ok(new { replayed });
    }).RequireAuthorization();
}

app.Run();

public partial class Program;
