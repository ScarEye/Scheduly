using Scheduly.BuildingBlocks.Messaging;
using Serilog.Context;

namespace Scheduly.BuildingBlocks.Web;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    public const int MaxLength = 128;

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString().Trim();
        var correlationId = incoming.Length is > 0 and <= MaxLength
            ? incoming
            : Guid.NewGuid().ToString("N");

        context.Request.Headers[HeaderName] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;
        context.TraceIdentifier = correlationId;
        Correlation.Set(correlationId);

        try
        {
            using (LogContext.PushProperty("CorrelationId", correlationId))
            {
                await next(context).ConfigureAwait(false);
            }
        }
        finally
        {
            Correlation.Set(null);
        }
    }
}
