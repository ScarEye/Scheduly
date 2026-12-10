using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Scheduly.BuildingBlocks.Web;

public static class SchedulyWebBuilder
{
    public static WebApplicationBuilder AddSchedulyDefaults(this WebApplicationBuilder builder, bool usesDatabase)
    {
        builder.Host.UseSerilog((_, _, configuration) =>
        {
            configuration
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Yarp", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Console(new CompactJsonFormatter());
        });

        builder.Services.AddProblemDetails();
        builder.Services.AddControllers();
        builder.Services.AddOpenApi();

        var checks = builder.Services.AddHealthChecks();
        if (usesDatabase)
        {
            var connectionString = builder.Configuration.GetConnectionString("Database");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("ConnectionStrings:Database is required.");
            }

            checks.AddNpgSql(connectionString, name: "database", tags: ["ready"]);
        }

        return builder;
    }

    public static WebApplication UseSchedulyDefaults(this WebApplication app, bool mapControllers)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseExceptionHandler();

        if (mapControllers)
        {
            app.MapControllers();
        }

        app.MapOpenApi();
        if (app.Environment.IsDevelopment() || string.Equals(app.Environment.EnvironmentName, "Docker", StringComparison.Ordinal))
        {
            app.MapScalarApiReference();
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false,
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("ready"),
        });

        return app;
    }
}
