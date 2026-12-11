using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scheduly.Staff.IntegrationTests;

[Collection(StaffCollection.Name)]
public sealed class StaffFlowTests(StaffInfra infra)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task OwnerInvites_Accepts_AndAssignsEmployee()
    {
        var businessId = Guid.NewGuid();
        var owner = StaffJwt.User(Guid.NewGuid(), businessId, "BusinessOwner");
        var employee = await InviteAndAcceptAsync(owner, businessId, $"ada-{Guid.NewGuid():N}@example.com", manageOwnSchedule: true);

        var haircut = await CreateServiceAsync(owner, new
        {
            name = "Haircut",
            durationMode = "Fixed",
            durationMinutes = 30,
            bufferBeforeMinutes = 0,
            bufferAfterMinutes = 0,
            priceMode = "Fixed",
            amountMinor = 2500,
            currency = "SEK",
            active = true,
        });
        var color = await CreateServiceAsync(owner, new
        {
            name = "Color",
            durationMode = "Flexible",
            minMinutes = 45,
            maxMinutes = 120,
            stepMinutes = 15,
            bufferBeforeMinutes = 0,
            bufferAfterMinutes = 10,
            priceMode = "PerStep",
            amountMinor = 1500,
            currency = "SEK",
            active = true,
        });

        var assigned = await AssignAsync(owner, haircut.Id, employee.Id);
        Assert.Contains(employee.Id, assigned.EmployeeIds);
        var flexible = await AssignAsync(owner, color.Id, employee.Id);
        Assert.Contains(employee.Id, flexible.EmployeeIds);
        Assert.Equal(30, haircut.DurationMinutes);
        Assert.Equal(15, color.StepMinutes);
    }

    [Fact]
    public async Task Assignment_OfEmployeeFromAnotherBusiness_Fails()
    {
        var businessA = Guid.NewGuid();
        var businessB = Guid.NewGuid();
        var ownerA = StaffJwt.User(Guid.NewGuid(), businessA, "BusinessOwner");
        var ownerB = StaffJwt.User(Guid.NewGuid(), businessB, "BusinessOwner");
        var employee = await InviteAndAcceptAsync(ownerA, businessA, $"other-{Guid.NewGuid():N}@example.com", manageOwnSchedule: false);
        var service = await CreateServiceAsync(ownerB, FixedHaircut());

        using var response = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/services/{service.Id}/assignments", ownerB, new { employeeId = employee.Id }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeactivatedEmployee_CannotBeNewlyAssigned()
    {
        var businessId = Guid.NewGuid();
        var owner = StaffJwt.User(Guid.NewGuid(), businessId, "BusinessOwner");
        var employee = await InviteAndAcceptAsync(owner, businessId, $"gone-{Guid.NewGuid():N}@example.com", manageOwnSchedule: false);
        var service = await CreateServiceAsync(owner, FixedHaircut());
        await AssignAsync(owner, service.Id, employee.Id);

        using (var deactivated = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/employees/{employee.Id}/deactivate", owner)))
        {
            Assert.Equal(HttpStatusCode.NoContent, deactivated.StatusCode);
        }

        var after = await ReadServiceAsync(owner, service.Id);
        Assert.DoesNotContain(employee.Id, after.EmployeeIds);

        using var again = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/services/{service.Id}/assignments", owner, new { employeeId = employee.Id }));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task EmployeeToken_CannotEditColleagueSchedule()
    {
        var businessId = Guid.NewGuid();
        var owner = StaffJwt.User(Guid.NewGuid(), businessId, "BusinessOwner");
        var firstEmail = $"one-{Guid.NewGuid():N}@example.com";
        var secondEmail = $"two-{Guid.NewGuid():N}@example.com";
        var first = await InviteAndAcceptAsync(owner, businessId, firstEmail, manageOwnSchedule: true);
        var second = await InviteAndAcceptAsync(owner, businessId, secondEmail, manageOwnSchedule: true);
        var firstToken = await LoginAsync(firstEmail);

        using var forbidden = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Put, $"/api/employees/{second.Id}/schedule", firstToken, MondaySchedule()));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var own = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Put, $"/api/employees/{first.Id}/schedule", firstToken, MondaySchedule()));
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
    }

    [Fact]
    public async Task TenantFilter_HidesRowsInBothDatabases()
    {
        var businessA = Guid.NewGuid();
        var businessB = Guid.NewGuid();
        var ownerA = StaffJwt.User(Guid.NewGuid(), businessA, "BusinessOwner");
        var ownerB = StaffJwt.User(Guid.NewGuid(), businessB, "BusinessOwner");
        var employee = await InviteAndAcceptAsync(ownerA, businessA, $"tenant-{Guid.NewGuid():N}@example.com", manageOwnSchedule: false);
        var service = await CreateServiceAsync(ownerA, FixedHaircut());

        using var hiddenEmployee = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/employees/{employee.Id}", ownerB));
        using var hiddenService = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/services/{service.Id}", ownerB));
        Assert.Equal(HttpStatusCode.NotFound, hiddenEmployee.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hiddenService.StatusCode);
    }

    [Fact]
    public async Task InternalEndpoints_AcceptInternalJwt_AndRejectUserJwt()
    {
        var businessId = Guid.NewGuid();
        var owner = StaffJwt.User(Guid.NewGuid(), businessId, "BusinessOwner");
        var employee = await InviteAndAcceptAsync(owner, businessId, $"cal-{Guid.NewGuid():N}@example.com", manageOwnSchedule: true);
        var service = await CreateServiceAsync(owner, FixedHaircut());
        var userToken = StaffJwt.User(employee.IdentityUserId!.Value, businessId, "Employee");
        var from = Uri.EscapeDataString("2026-12-10T00:00:00Z");
        var to = Uri.EscapeDataString("2026-12-11T00:00:00Z");
        var calendar = $"/internal/businesses/{businessId}/employees/{employee.Id}/calendar?from={from}&to={to}";
        var snapshot = $"/internal/businesses/{businessId}/services/{service.Id}";

        using var calendarOk = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, calendar, StaffJwt.Internal("employee.directory.read")));
        using var calendarRejected = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, calendar, userToken));
        using var serviceOk = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, snapshot, StaffJwt.Internal("catalog.services.read")));
        using var serviceRejected = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, snapshot, userToken));

        Assert.Equal(HttpStatusCode.OK, calendarOk.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, calendarRejected.StatusCode);
        Assert.Equal(HttpStatusCode.OK, serviceOk.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, serviceRejected.StatusCode);
    }

    [Fact]
    public async Task Other_business_cannot_read_or_write_ids()
    {
        var businessA = Guid.NewGuid();
        var businessB = Guid.NewGuid();
        var ownerA = StaffJwt.User(Guid.NewGuid(), businessA, "BusinessOwner");
        var ownerB = StaffJwt.User(Guid.NewGuid(), businessB, "BusinessOwner");
        var email = $"hidden-{Guid.NewGuid():N}@example.com";
        var employee = await InviteAndAcceptAsync(ownerA, businessA, email, manageOwnSchedule: false);
        var service = await CreateServiceAsync(ownerA, FixedHaircut());
        await AssignAsync(ownerA, service.Id, employee.Id);

        using var listedEmployees = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, "/api/employees", ownerB));
        using var listedServices = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, "/api/services", ownerB));
        var employeeList = await listedEmployees.Content.ReadAsStringAsync();
        var serviceList = await listedServices.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, listedEmployees.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listedServices.StatusCode);
        Assert.DoesNotContain(employee.Id.ToString(), employeeList, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(service.Id.ToString(), serviceList, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(email, employeeList, StringComparison.OrdinalIgnoreCase);

        using var getEmployee = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/employees/{employee.Id}", ownerB));
        using var updateEmployee = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Put, $"/api/employees/{employee.Id}", ownerB, new { name = "Taken", bookOnBehalf = true, manageOwnSchedule = true }));
        using var schedule = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Put, $"/api/employees/{employee.Id}/schedule", ownerB, MondaySchedule()));
        using var timeOff = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/employees/{employee.Id}/time-off", ownerB, new { startsAt = "2026-12-20T09:00:00Z", endsAt = "2026-12-20T12:00:00Z" }));
        using var removeTimeOff = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Delete, $"/api/employees/{employee.Id}/time-off/{Guid.NewGuid()}", ownerB));
        using var deactivate = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/employees/{employee.Id}/deactivate", ownerB));
        using var getService = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/services/{service.Id}", ownerB));
        using var updateService = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Put, $"/api/services/{service.Id}", ownerB, FixedHaircut()));
        using var assign = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Post, $"/api/services/{service.Id}/assignments", ownerB, new { employeeId = employee.Id }));
        using var unassign = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Delete, $"/api/services/{service.Id}/assignments/{employee.Id}", ownerB));

        Assert.Equal(HttpStatusCode.NotFound, getEmployee.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, updateEmployee.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, schedule.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, timeOff.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removeTimeOff.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, getService.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, updateService.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, assign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unassign.StatusCode);

        var stillThere = await ReadServiceAsync(ownerA, service.Id);
        Assert.Contains(employee.Id, stillThere.EmployeeIds);
        using var stillActive = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/employees/{employee.Id}", ownerA));
        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);

        var foreignEmail = $"foreign-{Guid.NewGuid():N}@example.com";
        using var foreignEmployee = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Post, "/api/employees", ownerB, new { email = foreignEmail, name = "Foreign", bookOnBehalf = false, manageOwnSchedule = false }));
        using var foreignService = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Post, "/api/services", ownerB, FixedHaircut()));
        Assert.Equal(HttpStatusCode.Created, foreignEmployee.StatusCode);
        Assert.Equal(HttpStatusCode.Created, foreignService.StatusCode);
        using var ownerEmployees = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, "/api/employees", ownerA));
        using var ownerServices = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, "/api/services", ownerA));
        Assert.DoesNotContain(foreignEmail, await ownerEmployees.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        var ownerServiceText = await ownerServices.Content.ReadAsStringAsync();
        var foreignServiceBody = await foreignService.Content.ReadFromJsonAsync<ServiceBody>(Json);
        Assert.NotNull(foreignServiceBody);
        Assert.DoesNotContain(foreignServiceBody.Id.ToString(), ownerServiceText, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<EmployeeBody> InviteAndAcceptAsync(string ownerToken, Guid businessId, string email, bool manageOwnSchedule)
    {
        using var invited = await infra.Employee.SendAsync(StaffHttp.Send(
            HttpMethod.Post,
            "/api/employees",
            ownerToken,
            new { email, name = "Staff", bookOnBehalf = false, manageOwnSchedule }));
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        var employee = await invited.Content.ReadFromJsonAsync<EmployeeBody>(Json);
        Assert.NotNull(employee);

        var invitation = infra.Mail.Invitations.Last(item => item.Email == email);
        using var accepted = await infra.Identity.SendAsync(StaffHttp.Send(
            HttpMethod.Post,
            "/api/identity/accept-invite",
            null,
            new { email, token = invitation.Token, password = "ChangeMe123!" }));
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);

        using var loaded = await infra.Employee.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/employees/{employee!.Id}", ownerToken));
        Assert.Equal(HttpStatusCode.OK, loaded.StatusCode);
        var active = await loaded.Content.ReadFromJsonAsync<EmployeeBody>(Json);
        Assert.NotNull(active);
        Assert.True(active!.Active);
        Assert.True(await infra.ActivationPublishedAsync(active.Id));
        return active;
    }

    private async Task<string> LoginAsync(string email)
    {
        using var response = await infra.Identity.SendAsync(StaffHttp.Send(
            HttpMethod.Post,
            "/api/identity/login",
            null,
            new { email, password = "ChangeMe123!" }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<AuthBody>(Json);
        Assert.NotNull(session);
        return session!.AccessToken;
    }

    private async Task<ServiceBody> CreateServiceAsync(string ownerToken, object body)
    {
        using var response = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Post, "/api/services", ownerToken, body));
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, text);
        return JsonSerializer.Deserialize<ServiceBody>(text, Json)!;
    }

    private async Task<ServiceBody> AssignAsync(string ownerToken, Guid serviceId, Guid employeeId)
    {
        using var response = await infra.Catalog.SendAsync(StaffHttp.Send(
            HttpMethod.Post,
            $"/api/services/{serviceId}/assignments",
            ownerToken,
            new { employeeId }));
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        return JsonSerializer.Deserialize<ServiceBody>(text, Json)!;
    }

    private async Task<ServiceBody> ReadServiceAsync(string ownerToken, Guid serviceId)
    {
        using var response = await infra.Catalog.SendAsync(StaffHttp.Send(HttpMethod.Get, $"/api/services/{serviceId}", ownerToken));
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        return JsonSerializer.Deserialize<ServiceBody>(text, Json)!;
    }

    private static object FixedHaircut() => new
    {
        name = "Haircut",
        durationMode = "Fixed",
        durationMinutes = 30,
        bufferBeforeMinutes = 0,
        bufferAfterMinutes = 0,
        priceMode = "Fixed",
        amountMinor = 2500,
        currency = "SEK",
        active = true,
    };

    private static object MondaySchedule() => new
    {
        hours = new[] { new { day = "Monday", startsAt = "09:00:00", endsAt = "17:00:00" } },
        breaks = new[] { new { day = "Monday", startsAt = "12:00:00", endsAt = "12:30:00" } },
        holidays = new[] { new { date = "2026-12-25", name = "Christmas" } },
    };

    private sealed record EmployeeBody(Guid Id, bool Active, Guid? IdentityUserId);

    private sealed record ServiceBody(Guid Id, int? DurationMinutes, int? StepMinutes, Guid[] EmployeeIds);

    private sealed record AuthBody(string AccessToken);
}
