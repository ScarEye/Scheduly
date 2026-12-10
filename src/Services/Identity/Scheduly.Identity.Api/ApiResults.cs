using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Identity.Api;

public static class ApiResults
{
    public static IActionResult From(ControllerBase controller, Result result, IActionResult success)
    {
        return result.IsSuccess ? success : Problem(controller, result.Failure!);
    }

    public static IActionResult From<T>(ControllerBase controller, Result<T> result, Func<T, IActionResult> success)
        where T : notnull
    {
        return result.IsSuccess && result.Value is not null
            ? success(result.Value)
            : Problem(controller, result.Failure!);
    }

    public static string ClientKey(HttpContext http)
    {
        var forwarded = http.Request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            return forwarded.Split(',')[0].Trim();
        }

        return http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private static IActionResult Problem(ControllerBase controller, Failure failure)
    {
        var status = failure.Code switch
        {
            FailureCodes.Validation => StatusCodes.Status400BadRequest,
            FailureCodes.Unauthorized => StatusCodes.Status401Unauthorized,
            FailureCodes.Forbidden => StatusCodes.Status403Forbidden,
            FailureCodes.NotFound => StatusCodes.Status404NotFound,
            FailureCodes.Conflict => StatusCodes.Status409Conflict,
            FailureCodes.RateLimited => StatusCodes.Status429TooManyRequests,
            FailureCodes.Dependency => StatusCodes.Status502BadGateway,
            _ => StatusCodes.Status500InternalServerError,
        };

        return controller.Problem(detail: failure.Detail, statusCode: status, title: failure.Code);
    }
}
