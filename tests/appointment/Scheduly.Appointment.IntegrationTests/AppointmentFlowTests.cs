using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.Appointment.Application;
using Scheduly.Appointment.Domain;
using Scheduly.Appointment.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Messaging;

namespace Scheduly.Appointment.IntegrationTests;

public sealed class AppointmentFlowTests(AppointmentInfra infra) : IClassFixture<AppointmentInfra>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Visit = new(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public async Task Overlapping_inserts_for_the_same_employee_commit_once()
    {
        await ResetAsync();
        infra.Factory.World.HoldOverlap = true;
        infra.Factory.World.Barrier = new Barrier(2);
        try
        {
            using var first = Client(owner: true);
            using var second = Client(owner: true);
            var left = PostStaffAsync(first, Visit, "overlap-a", "ada@example.com");
            var right = PostStaffAsync(second, Visit, "overlap-b", "bea@example.com");
            var responses = await Task.WhenAll(left, right);
            var codes = responses.Select(response => response.StatusCode).OrderBy(code => code).ToArray();
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], codes);
            Assert.Equal(1, await CountAsync(infra.Factory.World.BusinessId));
        }
        finally
        {
            infra.Factory.World.HoldOverlap = false;
            infra.Factory.World.Barrier = null;
        }
    }

    [Fact]
    public async Task Cancelled_row_allows_a_new_booking_on_that_range()
    {
        await ResetAsync();
        infra.Factory.World.CancelCutoffHours = 0;
        using var client = Client(owner: true);
        var created = await PostStaffAsync(client, Visit, "cancel-1", "ada@example.com");
        var body = await created.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(body);

        var cancelled = await client.PostAsync($"/api/appointments/{body.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        var again = await PostStaffAsync(client, Visit, "cancel-2", "bea@example.com");
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    [Fact]
    public async Task Buffer_overlap_is_rejected_when_visits_only_touch()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        Assert.Equal(HttpStatusCode.Created, (await PostStaffAsync(client, Visit, "buffer-1", "ada@example.com")).StatusCode);
        var touching = Visit.AddMinutes(30);
        var rejected = await PostStaffAsync(client, touching, "buffer-2", "bea@example.com");
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
    }

    [Fact]
    public async Task Guest_token_of_business_a_does_not_read_business_b()
    {
        await ResetAsync();
        using var guest = GuestClient();
        var first = await PostGuestAsync(guest, infra.Factory.World.BusinessId, Visit, "guest-a", "ada@example.com");
        var second = await PostGuestAsync(guest, infra.Factory.World.OtherBusinessId, Visit.AddHours(3), "guest-b", "bea@example.com");
        var bookingA = await first.Content.ReadFromJsonAsync<AppointmentView>(Json);
        var bookingB = await second.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.NotNull(bookingA);
        Assert.NotNull(bookingB);

        guest.DefaultRequestHeaders.Remove("Appointment-Token");
        guest.DefaultRequestHeaders.TryAddWithoutValidation("Appointment-Token", bookingA.ManagementToken);
        var loaded = await guest.GetAsync("/internal/guest/appointments");
        var view = await loaded.Content.ReadFromJsonAsync<AppointmentView>(Json);
        var text = await loaded.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, loaded.StatusCode);
        Assert.NotNull(view);
        Assert.Equal(infra.Factory.World.BusinessId, view.BusinessId);
        Assert.Equal("ada@example.com", view.CustomerEmail);
        Assert.DoesNotContain("bea@example.com", text, StringComparison.OrdinalIgnoreCase);
        Assert.Null(view.ManagementToken);
    }

    [Fact]
    public async Task Staff_of_business_a_does_not_list_business_b()
    {
        await ResetAsync();
        using var ownerA = Client(owner: true);
        var created = await PostStaffAsync(ownerA, Visit, "tenant-a", "ada@example.com");
        var booking = await created.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.NotNull(booking);

        using var ownerB = Client(owner: true, infra.Factory.World.OtherBusinessId);
        var list = await ownerB.GetFromJsonAsync<List<AppointmentView>>("/api/appointments?view=day&date=2026-06-15", Json);
        var direct = await ownerB.GetAsync($"/api/appointments/{booking.Id}");
        Assert.NotNull(list);
        Assert.Empty(list);
        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
    }

    [Fact]
    public async Task Idempotency_replay_does_not_create_a_second_row()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        var body = Body(Visit, "ada@example.com");
        var first = await PostRawAsync(client, "/api/appointments", body, "same-key");
        var second = await PostRawAsync(client, "/api/appointments", body, "same-key");
        var left = await first.Content.ReadFromJsonAsync<AppointmentView>(Json);
        var right = await second.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(left!.Id, right!.Id);
        Assert.Equal(1, await CountAsync(infra.Factory.World.BusinessId));

        var changed = body.Replace("ada@example.com", "bea@example.com", StringComparison.Ordinal);
        var conflict = await PostRawAsync(client, "/api/appointments", changed, "same-key");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(1, await CountAsync(infra.Factory.World.BusinessId));
    }

    [Fact]
    public async Task Flexible_guest_duration_off_the_step_is_400()
    {
        await ResetAsync();
        infra.Factory.World.DurationMode = "Flexible";
        infra.Factory.World.DurationMinutes = null;
        infra.Factory.World.MinimumMinutes = 45;
        infra.Factory.World.MaximumMinutes = 120;
        infra.Factory.World.StepMinutes = 15;
        using var guest = GuestClient();
        var response = await PostGuestAsync(guest, infra.Factory.World.BusinessId, Visit, "flex", "ada@example.com", 50);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Staff_override_outside_the_guest_grid_stores_the_actor()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        var response = await PostStaffAsync(client, Visit, "override", "ada@example.com", duration: 50, reason: "Called ahead");
        var booking = await response.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(booking);
        Assert.Equal(50, booking.DurationMinutes);
        Assert.Equal(infra.Factory.World.OwnerId, booking.OverrideActorId);
        Assert.Equal("Called ahead", booking.OverrideReason);
    }

    [Fact]
    public async Task Stored_token_hash_is_not_the_raw_token_and_blocked_ranges_follow_status()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        var created = await PostStaffAsync(client, Visit, "hash", "ada@example.com");
        var booking = await created.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.NotNull(booking?.ManagementToken);

        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
        var hash = await db.Appointments.Select(row => row.TokenHash).SingleAsync();
        Assert.NotEqual(booking.ManagementToken, Encoding.UTF8.GetString(hash));
        Assert.Equal(GuestTokens.Hash(booking.ManagementToken), hash);
        Assert.Equal(1, await db.History.CountAsync());

        using var blocks = infra.Factory.CreateClient();
        blocks.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Internal("appointment.blocks.read"));
        var busy = await blocks.GetFromJsonAsync<List<BlockedWindow>>(
            $"/internal/businesses/{infra.Factory.World.BusinessId}/employees/{infra.Factory.World.EmployeeId}/blocked-ranges?from=2026-06-15T00:00:00Z&to=2026-06-16T00:00:00Z",
            Json);
        Assert.NotNull(busy);
        Assert.Single(busy);
        var snapshot = await blocks.GetFromJsonAsync<List<SnapshotBody>>(
            $"/internal/businesses/{infra.Factory.World.BusinessId}/employees/{infra.Factory.World.EmployeeId}/blocked-ranges/snapshot",
            Json);
        Assert.NotNull(snapshot);
        Assert.Equal(booking.Id, Assert.Single(snapshot).AppointmentId);

        infra.Factory.World.CancelCutoffHours = 0;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/appointments/{booking.Id}/cancel", null)).StatusCode);
        var free = await blocks.GetFromJsonAsync<List<BlockedWindow>>(
            $"/internal/businesses/{infra.Factory.World.BusinessId}/employees/{infra.Factory.World.EmployeeId}/blocked-ranges?from=2026-06-15T00:00:00Z&to=2026-06-16T00:00:00Z",
            Json);
        Assert.NotNull(free);
        Assert.Empty(free);
        var cleared = await blocks.GetFromJsonAsync<List<SnapshotBody>>(
            $"/internal/businesses/{infra.Factory.World.BusinessId}/employees/{infra.Factory.World.EmployeeId}/blocked-ranges/snapshot",
            Json);
        Assert.NotNull(cleared);
        Assert.Empty(cleared);
    }

    [Fact]
    public async Task Booking_stays_confirmed_when_notification_is_down()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        var created = await PostStaffAsync(client, Visit, "mail-independent", "ada@example.com");
        var body = await created.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(body?.ManagementToken));

        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
        var row = await db.Appointments.SingleAsync(item => item.Id == body!.Id);
        Assert.Equal("confirmed", row.Status);
        Assert.DoesNotContain(body.ManagementToken!, System.Text.Encoding.UTF8.GetString(row.TokenHash), StringComparison.Ordinal);
        var payload = await db.Set<OutboxMessage>().Where(item => item.Type == "AppointmentBooked").Select(item => item.Payload).SingleAsync();
        Assert.Contains(body.ManagementToken!, payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_employee_skips_a_conflicting_candidate()
    {
        await ResetAsync();
        var start = new DateTimeOffset(2026, 6, 15, 11, 0, 0, TimeSpan.FromHours(2));
        using var client = Client(owner: true);
        Assert.Equal(HttpStatusCode.Created, (await PostStaffAsync(client, start, "held", "ada@example.com", infra.Factory.World.EmployeeId)).StatusCode);

        infra.Factory.World.Candidates = [infra.Factory.World.EmployeeId, infra.Factory.World.OtherEmployeeId];
        using var guest = GuestClient();
        var response = await PostGuestAsync(guest, infra.Factory.World.BusinessId, start, "any", "bea@example.com", anyEmployee: true);
        var booking = await response.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(infra.Factory.World.OtherEmployeeId, booking!.EmployeeId);
    }

    [Fact]
    public async Task Other_business_cannot_mutate_an_appointment()
    {
        await ResetAsync();
        using var ownerA = Client(owner: true);
        var created = await PostStaffAsync(ownerA, Visit, "tenant-write", "ada@example.com");
        var booking = await created.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(booking);

        using var ownerB = Client(owner: true, infra.Factory.World.OtherBusinessId);
        var foreign = await PostStaffAsync(ownerB, Visit.AddHours(4), "tenant-write-b", "bea@example.com");
        Assert.Equal(HttpStatusCode.Created, foreign.StatusCode);

        var cancel = await ownerB.PostAsync($"/api/appointments/{booking.Id}/cancel", null);
        var reschedule = await SendJsonAsync(ownerB, HttpMethod.Post, $"/api/appointments/{booking.Id}/reschedule", JsonSerializer.Serialize(new { start = Visit.AddHours(2) }, Json));
        var status = await SendJsonAsync(ownerB, HttpMethod.Post, $"/api/appointments/{booking.Id}/status", JsonSerializer.Serialize(new { status = "completed" }, Json));
        var list = await ownerA.GetStringAsync("/api/appointments?view=day&date=2026-06-15");

        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, reschedule.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Contains("ada@example.com", list, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bea@example.com", list, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Concurrent_reschedules_of_one_slot_commit_once()
    {
        await ResetAsync();
        using var client = Client(owner: true);
        var first = await PostStaffAsync(client, Visit, "move-a", "ada@example.com");
        var second = await PostStaffAsync(client, Visit.AddHours(4), "move-b", "bea@example.com");
        var left = await first.Content.ReadFromJsonAsync<AppointmentView>(Json);
        var right = await second.Content.ReadFromJsonAsync<AppointmentView>(Json);
        Assert.NotNull(left);
        Assert.NotNull(right);

        var target = JsonSerializer.Serialize(new { start = Visit.AddHours(2) }, Json);
        using var one = Client(owner: true);
        using var two = Client(owner: true);
        var moved = await Task.WhenAll(
            SendJsonAsync(one, HttpMethod.Post, $"/api/appointments/{left.Id}/reschedule", target),
            SendJsonAsync(two, HttpMethod.Post, $"/api/appointments/{right.Id}/reschedule", target));
        var codes = moved.Select(response => response.StatusCode).OrderBy(code => code).ToArray();

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], codes);
        Assert.Equal(2, await CountAsync(infra.Factory.World.BusinessId));
    }

    private HttpClient Client(bool owner, Guid? businessId = null)
    {
        var client = infra.Factory.CreateClient();
        var business = businessId ?? infra.Factory.World.BusinessId;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwt.User(infra.Factory.World.OwnerId, business, owner ? "BusinessOwner" : "Employee"));
        return client;
    }

    private HttpClient GuestClient()
    {
        var client = infra.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Internal("appointment.guest"));
        return client;
    }

    private Task<HttpResponseMessage> PostStaffAsync(
        HttpClient client,
        DateTimeOffset start,
        string key,
        string email,
        Guid? employee = null,
        int? duration = null,
        string? reason = null) =>
        PostRawAsync(client, "/api/appointments", Body(start, email, employee ?? infra.Factory.World.EmployeeId, duration, reason), key);

    private Task<HttpResponseMessage> PostGuestAsync(
        HttpClient client,
        Guid businessId,
        DateTimeOffset start,
        string key,
        string email,
        int? duration = null,
        bool anyEmployee = false) =>
        PostRawAsync(
            client,
            $"/internal/businesses/{businessId}/appointments",
            Body(start, email, infra.Factory.World.EmployeeId, duration, null, includeEmployee: !anyEmployee),
            key);

    private static async Task<HttpResponseMessage> SendJsonAsync(HttpClient client, HttpMethod method, string path, string body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string path, string body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    private string Body(DateTimeOffset start, string email, Guid? employee = null, int? duration = null, string? reason = null, bool includeEmployee = true)
    {
        var payload = new Dictionary<string, object?>
        {
            ["serviceId"] = infra.Factory.World.ServiceId,
            ["start"] = start,
            ["customerName"] = "Ada",
            ["customerEmail"] = email,
        };
        if (includeEmployee)
        {
            payload["employeeId"] = employee ?? infra.Factory.World.EmployeeId;
        }

        if (duration is int minutes)
        {
            payload["durationMinutes"] = minutes;
        }

        if (reason is not null)
        {
            payload["overrideReason"] = reason;
        }

        return JsonSerializer.Serialize(payload, Json);
    }

    private async Task<int> CountAsync(Guid businessId)
    {
        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
        return await db.Appointments.CountAsync(row => row.BusinessId == businessId);
    }

    private async Task ResetAsync()
    {
        infra.Factory.World.Reset();
        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE appointment_history, idempotency_key, appointment, outbox_message CASCADE");
    }

    private sealed record SnapshotBody(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End);
}
