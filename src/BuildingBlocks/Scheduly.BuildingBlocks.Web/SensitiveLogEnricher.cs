using Serilog.Core;
using Serilog.Events;

namespace Scheduly.BuildingBlocks.Web;

public sealed class ActivityEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = System.Diagnostics.Activity.Current;
        if (activity is null)
        {
            return;
        }

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TraceId", activity.TraceId.ToHexString()));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("SpanId", activity.SpanId.ToHexString()));
    }
}

public sealed class SensitiveLogEnricher : ILogEventEnricher
{
    private static readonly string[] SensitiveNames = ["email", "phone", "token", "password", "authorization", "secret", "cookie"];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var property in logEvent.Properties.ToArray())
        {
            if (property.Key is "TraceId" or "SpanId" or "CorrelationId" or "RequestMethod" or "StatusCode" or "Elapsed")
            {
                continue;
            }

            var replacement = Replacement(property.Key, property.Value);
            if (replacement is null)
            {
                continue;
            }

            logEvent.RemovePropertyIfPresent(property.Key);
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(property.Key, replacement));
        }
    }

    private static string? Replacement(string name, LogEventPropertyValue value)
    {
        if (SensitiveNames.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase)))
        {
            return "[redacted]";
        }

        if (value is not ScalarValue { Value: string text })
        {
            return null;
        }

        if (text.Contains('@', StringComparison.Ordinal))
        {
            return "[redacted]";
        }

        if (name.Contains("path", StringComparison.OrdinalIgnoreCase) && text.Contains("/api/public/appointments/", StringComparison.OrdinalIgnoreCase))
        {
            return RequestPathRedactor.Redact(text);
        }

        return null;
    }
}
