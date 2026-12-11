using System.Text.Json.Serialization;
using Scheduly.BuildingBlocks.Web;
using Scheduly.Employee.Api;
using Scheduly.Employee.Application;
using Scheduly.Employee.Infrastructure;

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
builder.Services.AddEmployeeApplication();
builder.Services.AddEmployeeInfrastructure(builder.Configuration);
builder.Services.AddScoped<HttpTenantContext>();
builder.Services.AddScoped<Scheduly.Employee.Application.Tenancy.ITenantContext>(provider => provider.GetRequiredService<HttpTenantContext>());
builder.Services.AddSchedulyAuthentication(builder.Configuration);
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("EmployeeDirectoryRead", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "employee.directory.read");
    });
    options.AddPolicy("EmployeeActivation", policy =>
    {
        policy.AddAuthenticationSchemes(SchedulyAuthentication.InternalScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim("scope", "employee.activation");
    });
});

var app = builder.Build();
await EmployeeInfrastructure.PrepareEmployeeAsync(app.Services);
app.UseSchedulyDefaults(mapControllers: false);
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantContextMiddleware>();
app.MapControllers();
app.Run();

public partial class Program;
