using System.Security.Claims;
using Scheduly.Employee.Application.Tenancy;

namespace Scheduly.Employee.Api;

public sealed class HttpTenantContext : ITenantContext
{
    public Guid? UserId { get; private set; }

    public Guid? BusinessId { get; private set; }

    public bool IsOwner { get; private set; }

    public void Apply(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            UserId = null;
            BusinessId = null;
            IsOwner = false;
            return;
        }

        UserId = Guid.TryParse(user.FindFirst("sub")?.Value, out var userId) ? userId : null;
        BusinessId = Guid.TryParse(user.FindFirst("business_id")?.Value, out var businessId) ? businessId : null;
        IsOwner = string.Equals(user.FindFirst("role")?.Value, "BusinessOwner", StringComparison.Ordinal);
    }

    public void UseBusiness(Guid businessId) => BusinessId = businessId;
}

public sealed class TenantContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, HttpTenantContext tenant)
    {
        tenant.Apply(context.User);
        await next(context);
    }
}
