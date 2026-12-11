using Scheduly.BookingBff;
using Scheduly.BuildingBlocks.Web;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: false);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient("identity", (_, client) => Configure(client, builder.Configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
builder.Services.AddHttpClient("business", (_, client) => Configure(client, builder.Configuration["Business:BaseUrl"], "Business:BaseUrl"));
builder.Services.AddHttpClient("catalog", (_, client) => Configure(client, builder.Configuration["Catalog:BaseUrl"], "Catalog:BaseUrl"));
builder.Services.AddHttpClient("employee", (_, client) => Configure(client, builder.Configuration["Employee:BaseUrl"], "Employee:BaseUrl"));
builder.Services.AddHttpClient("appointment", (_, client) => Configure(client, builder.Configuration["Appointment:BaseUrl"], "Appointment:BaseUrl"));
builder.Services.AddHttpClient<PublicAvailability>((_, client) => Configure(client, builder.Configuration["Availability:BaseUrl"], "Availability:BaseUrl"));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var connectionString = builder.Configuration.GetConnectionString("Redis");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("ConnectionStrings:Redis is required.");
    }

    return ConnectionMultiplexer.Connect(connectionString);
});
builder.Services.AddSingleton<IBookingRateLimiter, RedisBookingRateLimiter>();
builder.Services.AddSingleton<PublicBooking>();

var app = builder.Build();
app.UseSchedulyDefaults(mapControllers: true);
app.Run();

static void Configure(HttpClient client, string? baseUrl, string settingName)
{
    if (string.IsNullOrWhiteSpace(baseUrl))
    {
        throw new InvalidOperationException($"{settingName} is required.");
    }

    client.BaseAddress = baseUrl.EndsWith('/') ? new Uri(baseUrl) : new Uri(baseUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
}

public partial class Program;
