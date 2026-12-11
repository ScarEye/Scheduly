using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Business.Infrastructure.Persistence;

namespace Scheduly.Business.IntegrationTests;

[Collection(BusinessCollection.Name)]
public sealed class BusinessFlowTests(BusinessInfra infra)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Create_conflicts_on_a_duplicate_slug_and_binds_the_owner()
    {
        using var client = infra.Factory.CreateClient();
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var slug = $"salon-{Guid.NewGuid():N}"[..20];

        Authorize(client, TestJwt.User(ownerA));
        var created = await client.PostAsJsonAsync("/api/businesses", Body("North Salon", slug));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var business = await created.Content.ReadFromJsonAsync<BusinessBody>(Json);
        Assert.NotNull(business);
        Assert.Equal(60, business.Policy.MinimumNoticeMinutes);
        Assert.Equal(60, business.Policy.MaximumAdvanceDays);
        Assert.Equal(15, business.Policy.SlotGridMinutes);
        Assert.Equal(24, business.Policy.CancelCutoffHours);
        Assert.Equal(24, business.Policy.RescheduleCutoffHours);
        Assert.Contains(infra.Factory.Directory.Binds, bind => bind.UserId == ownerA && bind.BusinessId == business.Id);
        await AssertEventsStoredAsync(business.Id);

        Authorize(client, TestJwt.User(ownerB));
        var duplicate = await client.PostAsJsonAsync("/api/businesses", Body("Other Salon", slug));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task A_second_owner_cannot_read_or_retarget_the_first_business()
    {
        using var client = infra.Factory.CreateClient();
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();

        Authorize(client, TestJwt.User(ownerA));
        var createdA = await client.PostAsJsonAsync("/api/businesses", Body("Alpha", $"alpha-{Guid.NewGuid():N}"[..18]));
        var businessA = await createdA.Content.ReadFromJsonAsync<BusinessBody>(Json);
        Assert.NotNull(businessA);

        Authorize(client, TestJwt.User(ownerB));
        var createdB = await client.PostAsJsonAsync("/api/businesses", Body("Beta", $"beta-{Guid.NewGuid():N}"[..18]));
        var businessB = await createdB.Content.ReadFromJsonAsync<BusinessBody>(Json);
        Assert.NotNull(businessB);

        Authorize(client, TestJwt.User(ownerB, businessB.Id, "BusinessOwner"));
        var current = await client.GetFromJsonAsync<BusinessBody>("/api/businesses/current", Json);
        Assert.NotNull(current);
        Assert.Equal(businessB.Id, current.Id);
        Assert.NotEqual(businessA.Slug, current.Slug);

        var update = Body("Beta renamed", businessB.Slug);
        update["businessId"] = businessA.Id;
        var updated = await client.PutAsJsonAsync("/api/businesses/current", update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/businesses/current/hours", new
        {
            hours = new[] { new { day = "Tuesday", open = "10:00:00", close = "16:00:00" } },
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/businesses/current/policies", new
        {
            minimumNoticeMinutes = 90,
            maximumAdvanceDays = 30,
            slotGridMinutes = 15,
            cancelCutoffHours = 12,
            rescheduleCutoffHours = 12,
        })).StatusCode);

        Authorize(client, TestJwt.User(ownerA, businessA.Id, "BusinessOwner"));
        var alpha = await client.GetFromJsonAsync<BusinessBody>("/api/businesses/current", Json);
        Assert.NotNull(alpha);
        Assert.Equal("Alpha", alpha.Name);
        Assert.Equal(businessA.Id, alpha.Id);
        Assert.Equal(60, alpha.Policy.MinimumNoticeMinutes);
        var alphaJson = await client.GetStringAsync("/api/businesses/current");
        Assert.Contains("Monday", alphaJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Tuesday", alphaJson, StringComparison.Ordinal);

        Authorize(client, TestJwt.User(ownerB, businessB.Id, "BusinessOwner"));
        var beta = await client.GetFromJsonAsync<BusinessBody>("/api/businesses/current", Json);
        Assert.NotNull(beta);
        Assert.Equal("Beta renamed", beta.Name);
        Assert.Equal(businessB.Id, beta.Id);
    }

    [Fact]
    public async Task Suspend_makes_the_internal_slug_not_bookable()
    {
        using var client = infra.Factory.CreateClient();
        var owner = Guid.NewGuid();
        var slug = $"gamma-{Guid.NewGuid():N}"[..18];
        Authorize(client, TestJwt.User(owner));
        var created = await client.PostAsJsonAsync("/api/businesses", Body("Gamma", slug));
        var business = await created.Content.ReadFromJsonAsync<BusinessBody>(Json);
        Assert.NotNull(business);

        Authorize(client, TestJwt.User(owner, business.Id, "BusinessOwner"));
        var forbidden = await client.PostAsync($"/api/admin/businesses/{business.Id}/suspend", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        Authorize(client, TestJwt.User(Guid.NewGuid(), role: "PlatformAdmin"));
        var suspended = await client.PostAsync($"/api/admin/businesses/{business.Id}/suspend", null);
        Assert.Equal(HttpStatusCode.NoContent, suspended.StatusCode);

        Authorize(client, TestJwt.Internal("business.profile.read"));
        var hidden = await client.GetFromJsonAsync<PublicBody>($"/internal/businesses/by-slug/{slug}", Json);
        Assert.NotNull(hidden);
        Assert.False(hidden.AcceptsBookings);

        Authorize(client, TestJwt.User(Guid.NewGuid(), role: "PlatformAdmin"));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/admin/businesses/{business.Id}/activate", null)).StatusCode);

        Authorize(client, TestJwt.Internal("business.profile.read"));
        var visible = await client.GetFromJsonAsync<PublicBody>($"/internal/businesses/by-slug/{slug}", Json);
        Assert.NotNull(visible);
        Assert.True(visible.AcceptsBookings);
    }

    [Fact]
    public async Task Failed_owner_bind_rolls_the_business_and_its_events_back()
    {
        infra.Factory.Directory.FailNext = true;
        using var client = infra.Factory.CreateClient();
        var slug = $"rollback-{Guid.NewGuid():N}"[..18];
        Authorize(client, TestJwt.User(Guid.NewGuid()));
        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyBusinessDbContext>();
        var before = await db.Set<OutboxMessage>().CountAsync();

        var created = await client.PostAsJsonAsync("/api/businesses", Body("Rollback Salon", slug));

        Assert.Equal(HttpStatusCode.BadGateway, created.StatusCode);
        Assert.False(await db.Businesses.IgnoreQueryFilters().AnyAsync(profile => profile.Slug == slug));
        Assert.Equal(before, await db.Set<OutboxMessage>().CountAsync());
    }

    private async Task AssertEventsStoredAsync(Guid businessId)
    {
        using var scope = infra.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyBusinessDbContext>();
        var id = businessId.ToString("D");
        var rows = await db.Set<OutboxMessage>().Select(row => new { row.Type, row.Payload }).ToListAsync();
        Assert.Contains(rows, row => row.Type == "OpeningHoursChanged" && row.Payload.Contains(id, StringComparison.Ordinal));
        Assert.Contains(rows, row => row.Type == "BookingPolicyChanged" && row.Payload.Contains(id, StringComparison.Ordinal));
    }

    private static void Authorize(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static Dictionary<string, object?> Body(string name, string slug) => new()
    {
        ["name"] = name,
        ["slug"] = slug,
        ["description"] = "A studio",
        ["contactEmail"] = "desk@example.com",
        ["logoUrl"] = "https://cdn.example/logo.png",
        ["coverUrl"] = "https://cdn.example/cover.png",
        ["timeZoneId"] = "Europe/Stockholm",
        ["addressLine1"] = "1 Main",
        ["city"] = "Stockholm",
        ["country"] = "SE",
        ["hours"] = new object[]
        {
            new { day = "Monday", open = "09:00:00", close = "17:00:00" },
        },
    };

    private sealed record BusinessBody(Guid Id, string Name, string Slug, PolicyBody Policy);

    private sealed record PolicyBody(int MinimumNoticeMinutes, int MaximumAdvanceDays, int SlotGridMinutes, int CancelCutoffHours, int RescheduleCutoffHours);

    private sealed record PublicBody(Guid BusinessId, string Slug, bool AcceptsBookings);
}
