using System.Text.Json.Serialization;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Business.Application;
using Scheduly.Business.Infrastructure;
using Scheduly.Business.Api;

MigrateCommand.Configure(args);
var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);
builder.AddSchedulyRabbitHealth();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddBusinessApplication();
builder.Services.AddBusinessInfrastructure(builder.Configuration);
builder.Services.AddScoped<HttpTenantContext>();
builder.Services.AddScoped<Scheduly.Business.Application.Tenancy.ITenantContext>(provider => provider.GetRequiredService<HttpTenantContext>());
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("BusinessProfileRead", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "business.profile.read");
    });
});

var app = builder.Build();
await BusinessInfrastructure.PrepareBusinessAsync(app.Services);
if (MigrateCommand.Requested(args))
{
    return;
}

app.UseSchedulyDefaults(mapControllers: false);
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantContextMiddleware>();
app.MapControllers();
app.Run();

public partial class Program;
