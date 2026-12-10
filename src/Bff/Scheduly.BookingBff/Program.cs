using Scheduly.BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddSchedulyDefaults(usesDatabase: false);

var app = builder.Build();
app.UseSchedulyDefaults(mapControllers: true);
app.Run();
