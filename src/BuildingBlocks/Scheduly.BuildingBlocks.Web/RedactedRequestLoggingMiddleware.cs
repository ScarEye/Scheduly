using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Scheduly.BuildingBlocks.Web;

public sealed class RedactedRequestLoggingMiddleware(RequestDelegate next, ILogger<RedactedRequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(start);
            logger.LogInformation(
                "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms",
                context.Request.Method,
                RequestPathRedactor.Redact(context.Request.Path.Value),
                context.Response.StatusCode,
                elapsed.TotalMilliseconds);
        }
    }
}
