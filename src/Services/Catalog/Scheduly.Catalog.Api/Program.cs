using System.Text.Json.Serialization;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Catalog.Api;
using Scheduly.Catalog.Application;
using Scheduly.Catalog.Infrastructure;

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
builder.Services.AddCatalogApplication();
builder.Services.AddCatalogInfrastructure(builder.Configuration);
builder.Services.AddScoped<HttpTenantContext>();
builder.Services.AddScoped<Scheduly.Catalog.Application.Tenancy.ITenantContext>(provider => provider.GetRequiredService<HttpTenantContext>());
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CatalogServiceRead", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "catalog.services.read");
    });
    options.AddPolicy("CatalogAssignmentRevoke", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "catalog.assignments.revoke");
    });
});

var app = builder.Build();
await CatalogInfrastructure.PrepareCatalogAsync(app.Services);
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
