using Scheduly.BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: true);

var app = builder.Build();
app.UseSchedulyDefaults(mapControllers: true);
app.Run();