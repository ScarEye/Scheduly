using Scheduly.BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);
builder.AddSchedulyDefaults(usesDatabase: false);
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();
app.UseSchedulyDefaults(mapControllers: false);
app.MapReverseProxy();
app.Run();

public partial class Program;
