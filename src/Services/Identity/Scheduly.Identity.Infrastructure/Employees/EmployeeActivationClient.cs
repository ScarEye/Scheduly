using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Invitations;

namespace Scheduly.Identity.Infrastructure.Employees;

public sealed class EmployeeActivationClient(HttpClient http, IConfiguration configuration, IAccessTokens tokens, TimeProvider time) : IEmployeeActivation
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result> ActivateAsync(Guid identityUserId, Guid businessId, CancellationToken cancellationToken)
    {
        if (http.BaseAddress is null || string.IsNullOrWhiteSpace(configuration["Employee:BaseUrl"]))
        {
            return Result.Fail(FailureCodes.Dependency, "Employee activation is not configured.");
        }

        var access = tokens.CreateInternalToken("identity", "employee.activation", time.GetUtcNow());
        using var request = new HttpRequestMessage(HttpMethod.Post, $"internal/businesses/{businessId}/activations");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        request.Content = JsonContent.Create(new { identityUserId }, options: Json);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return Result.Success();
        }

        var detail = response.StatusCode == System.Net.HttpStatusCode.NotFound
            ? "The invited employee was not found."
            : "Employee activation failed.";
        return Result.Fail(FailureCodes.Dependency, detail);
    }
}
