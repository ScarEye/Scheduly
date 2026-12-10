using System.Security.Claims;
using Scheduly.Business.Application.Tenancy;

namespace Scheduly.Business.Api;

public sealed class HttpTenantContext : ITenantContext
{
    public Guid? UserId { get; private set; }

    public Guid? BusinessId { get; private set; }

    public bool IsPlatformAdmin { get; private set; }

    public void Apply(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            UserId = null;
            BusinessId = null;
            IsPlatformAdmin = false;
            return;
        }

        UserId = Guid.TryParse(user.FindFirst("sub")?.Value, out var userId) ? userId : null;
        BusinessId = Guid.TryParse(user.FindFirst("business_id")?.Value, out var businessId) ? businessId : null;
        IsPlatformAdmin = string.Equals(user.FindFirst("role")?.Value, "PlatformAdmin", StringComparison.Ordinal);
    }
}

public sealed class TenantContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, HttpTenantContext tenant)
    {
        tenant.Apply(context.User);
        await next(context);
    }
}
