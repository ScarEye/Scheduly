using Microsoft.AspNetCore.Mvc;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Appointment.Api;

public static class ApiResults
{
    public static IActionResult From<T>(ControllerBase controller, Result<T> result, Func<T, IActionResult> success)
        where T : notnull
    {
        return result.IsSuccess && result.Value is not null
            ? success(result.Value)
            : Problem(controller, result.Failure!);
    }

    private static IActionResult Problem(ControllerBase controller, Failure failure)
    {
        if (failure.Code == FailureCodes.Conflict && failure.Detail.Contains("no longer available", StringComparison.Ordinal))
        {
            SchedulyMetrics.BookingConflicts.Add(1);
        }

        var status = failure.Code switch
        {
            FailureCodes.Validation => StatusCodes.Status400BadRequest,
            FailureCodes.Unauthorized => StatusCodes.Status401Unauthorized,
            FailureCodes.Forbidden => StatusCodes.Status403Forbidden,
            FailureCodes.NotFound => StatusCodes.Status404NotFound,
            FailureCodes.Conflict => StatusCodes.Status409Conflict,
            FailureCodes.RateLimited => StatusCodes.Status429TooManyRequests,
            FailureCodes.Dependency => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };

        return controller.Problem(detail: failure.Detail, statusCode: status, title: failure.Code);
    }
}
