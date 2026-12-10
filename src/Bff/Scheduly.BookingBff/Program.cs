using Scheduly.BookingBff;
using Scheduly.BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: false);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient("identity", (_, client) => Configure(client, builder.Configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
builder.Services.AddHttpClient("business", (_, client) => Configure(client, builder.Configuration["Business:BaseUrl"], "Business:BaseUrl"));
builder.Services.AddHttpClient<PublicAvailability>((_, client) => Configure(client, builder.Configuration["Availability:BaseUrl"], "Availability:BaseUrl"));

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
