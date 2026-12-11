using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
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
                .MinimumLevel.Override("OpenTelemetry", LogEventLevel.Warning)
                .MinimumLevel.Override("Yarp", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .Enrich.With<ActivityEnricher>()
                .Enrich.With<SensitiveLogEnricher>()
                .WriteTo.Console(new CompactJsonFormatter());
        });

        var serviceName = builder.Configuration["OpenTelemetry:ServiceName"];
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            serviceName = builder.Environment.ApplicationName;
        }

        var otlp = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing.AddSource(SchedulyActivity.Name).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(otlp))
                {
                    tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlp));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(SchedulyMetrics.MeterName).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(otlp))
                {
                    metrics.AddOtlpExporter(options => options.Endpoint = new Uri(otlp));
                }
            });
        SchedulyMetrics.Touch();
        OutboxMetrics.Touch();

        builder.Services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                if (builder.Environment.IsEnvironment("Testing") && context.Exception is not null)
                {
                    var parts = new List<string>();
                    for (var current = context.Exception; current is not null && parts.Count < 5; current = current.InnerException)
                    {
                        parts.Add(current.GetType().Name + ": " + current.Message);
                    }

                    context.ProblemDetails.Detail = string.Join(" | ", parts);
                }
            };
        });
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

    public static WebApplicationBuilder AddSchedulyRabbitHealth(this WebApplicationBuilder builder)
    {
        var rabbit = builder.Configuration.GetConnectionString("RabbitMQ");
        if (!string.IsNullOrWhiteSpace(rabbit))
        {
            builder.Services.AddHealthChecks().AddCheck("rabbitmq", new RabbitMqHealthCheck(rabbit), tags: ["ready"]);
        }

        return builder;
    }

    public static WebApplication UseSchedulyDefaults(this WebApplication app, bool mapControllers)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<RedactedRequestLoggingMiddleware>();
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

    public static WebApplication UseQueryTenant(this WebApplication app)
    {
        app.UseMiddleware<QueryTenantMiddleware>();
        return app;
    }
}
