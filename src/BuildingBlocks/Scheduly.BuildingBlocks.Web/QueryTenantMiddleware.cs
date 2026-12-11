using Scheduly.BuildingBlocks.Application;

namespace Scheduly.BuildingBlocks.Web;

public sealed class QueryTenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IQueryTenant tenant)
    {
        if (Guid.TryParse(context.User.FindFirst("business_id")?.Value, out var fromClaim))
        {
            tenant.Use(fromClaim);
        }
        else if (context.Request.RouteValues.TryGetValue("businessId", out var routeValue)
            && Guid.TryParse(routeValue?.ToString(), out var fromRoute))
        {
            tenant.Use(fromRoute);
        }

        await next(context);
    }
}
